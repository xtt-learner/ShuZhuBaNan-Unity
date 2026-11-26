"""Check the source distribution or Git index without printing secret values."""
from __future__ import annotations

import argparse
import os
import re
import subprocess
from dataclasses import dataclass
from pathlib import Path, PurePosixPath

MAX_SOURCE_SIZE = 2 * 1024 * 1024
EMPTY_MARKERS = {
    "backend/data/.gitkeep", "backend/app/tour_texts/.gitkeep",
    "backend/app/temp/uploads/.gitkeep", "backend/app/temp/tts/.gitkeep",
}
PRIVATE_SUBTREES = ("backend/data/", "backend/app/tour_texts/", "backend/app/temp/")
EXACT_FILES = {
    "README.md", "LICENSE", ".gitignore", ".gitattributes",
    "backend/README.md", "backend/.gitignore", "backend/.dockerignore",
    "backend/.env.example", "backend/Dockerfile", "backend/docker-compose.yml",
    "backend/requirements.txt", "backend/com.py",
    "unity/Packages/manifest.json", "unity/Packages/packages-lock.json",
    "unity/ProjectSettings/ProjectVersion.txt",
}
SECRET_PATTERNS = (
    re.compile(r"\b(?:sk-[A-Za-z0-9_-]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|AKIA[A-Z0-9]{16}|AIza[\w-]{30,})\b"),
    re.compile(r"-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----"),
    re.compile(r"\b(?:postgres(?:ql)?|redis)://[^\s/:]+:[^\s/@]+@", re.I),
)


def allowed_source(path: str) -> bool:
    if path.startswith(PRIVATE_SUBTREES):
        return path in EMPTY_MARKERS
    if path in EXACT_FILES:
        return True
    p = PurePosixPath(path)
    if path.startswith(("tools/", "tests/")):
        return p.suffix == ".py"
    if path.startswith("docs/"):
        return p.suffix == ".md"
    if path.startswith("backend/app/"):
        return p.suffix == ".py" or path in {
            "backend/app/temp/uploads/.gitkeep", "backend/app/temp/tts/.gitkeep",
            "backend/app/tour_texts/.gitkeep",
        }
    if path.startswith("backend/scripts/"):
        return p.suffix in {".py", ".cmd", ".ps1", ".sh"}
    if path == "backend/data/.gitkeep":
        return True
    if path in {"unity/Assets/script.meta", "unity/Assets/Scripts.meta"}:
        return True
    if path.startswith(("unity/Assets/script/", "unity/Assets/Scripts/")):
        return p.suffix in {".cs", ".meta"}
    if path.startswith("unity/ProjectSettings/"):
        return p.suffix in {".asset", ".json"}
    return False


@dataclass(frozen=True)
class Finding:
    path: str
    reason: str


def audit_bytes(path: str, data: bytes) -> list[Finding]:
    if not allowed_source(path):
        return [Finding(path, "File is outside the source-only allowlist")]
    if path in EMPTY_MARKERS and data:
        return [Finding(path, "Directory marker must contain zero bytes")]
    if len(data) > MAX_SOURCE_SIZE:
        return [Finding(path, "Source file exceeds the 2 MiB review limit")]
    try:
        text = data.decode("utf-8-sig")
    except UnicodeError:
        return [Finding(path, "Binary payload is not permitted")]
    if "\x00" in text:
        return [Finding(path, "Binary payload is not permitted")]
    if any(pattern.search(text) for pattern in SECRET_PATTERNS):
        return [Finding(path, "Possible credential or private key; inspect locally")]
    if path.startswith("unity/ProjectSettings/"):
        for line in text.splitlines():
            field = re.match(r"^\s*([A-Za-z_][A-Za-z0-9_]*):[ \t]*(.*)$", line)
            if field and re.search(r"passcode|password|secret|token|api_?key|keystoreName$|keyaliasName$", field[1], re.I):
                if field[2].strip().strip("\"'"):
                    return [Finding(path, "Platform credential fields must be empty in the source distribution")]
    if path == "backend/.env.example":
        for line in text.splitlines():
            if not line.strip() or line.lstrip().startswith("#") or "=" not in line:
                continue
            key, value = line.split("=", 1)
            if re.search(r"KEY|TOKEN|SECRET", key, re.I) and value.strip().strip("\"'"):
                return [Finding(path, "Credential fields in the template must be empty")]
    return []


def audit_tree(root: Path) -> list[Finding]:
    root = Path(root).resolve()
    findings = []
    for directory, directories, files in os.walk(root, followlinks=False):
        base = Path(directory)
        for name in list(directories):
            p = base / name
            relative = p.relative_to(root).as_posix()
            if name == ".git":
                directories.remove(name)
                if base != root:
                    findings.append(Finding(relative, "Nested Git repository is not permitted"))
            elif p.is_symlink() or getattr(p, "is_junction", lambda: False)():
                directories.remove(name)
                findings.append(Finding(relative, "Linked directory is not permitted"))
        for name in files:
            p = base / name
            relative = p.relative_to(root).as_posix()
            if p.is_symlink():
                findings.append(Finding(relative, "Linked file is not permitted"))
            elif name == ".git" and base != root:
                findings.append(Finding(relative, "Nested Git repository is not permitted"))
            elif p.stat().st_size > MAX_SOURCE_SIZE:
                findings.append(Finding(relative, "File exceeds the 2 MiB review limit"))
            else:
                findings.extend(audit_bytes(relative, p.read_bytes()))
    return findings


def audit_index(root: Path) -> list[Finding]:
    root = Path(root).resolve()
    top = subprocess.check_output(["git", "-C", str(root), "rev-parse", "--show-toplevel"], stderr=subprocess.PIPE)
    if Path(top.decode().strip()).resolve() != root:
        raise ValueError("Initialize the unified directory as its own repository first")
    rows = subprocess.check_output(["git", "-C", str(root), "ls-files", "--stage", "-z"])
    findings = []
    for row in rows.split(b"\0"):
        if not row:
            continue
        header, name = row.split(b"\t", 1)
        mode, oid, stage = header.split()
        path = name.decode("utf-8")
        if mode != b"100644" and mode != b"100755":
            findings.append(Finding(path, "Links, submodules and non-regular files are not permitted"))
            continue
        if stage != b"0":
            findings.append(Finding(path, "Resolve the index conflict before publishing"))
            continue
        size = int(subprocess.check_output(["git", "-C", str(root), "cat-file", "-s", oid.decode()]))
        if size > MAX_SOURCE_SIZE:
            findings.append(Finding(path, "Staged file exceeds the 2 MiB review limit"))
            continue
        data = subprocess.check_output(["git", "-C", str(root), "cat-file", "blob", oid.decode()])
        findings.extend(audit_bytes(path, data))
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--staged", action="store_true", help="Inspect all indexed bytes instead of the working directory")
    args = parser.parse_args()
    try:
        findings = audit_index(args.root) if args.staged else audit_tree(args.root)
    except (OSError, ValueError, subprocess.SubprocessError) as exc:
        print("CHECK ERROR:", type(exc).__name__)
        return 2
    for finding in findings:
        print(f"FAIL {finding.path}: {finding.reason}")
    if findings:
        print(f"Rejected {len(findings)} file(s). No secret values are printed.")
        return 1
    print("PASS: source-only boundary and common credential checks")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
