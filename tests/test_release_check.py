from __future__ import annotations

import subprocess
import sys
import tempfile
import shutil
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from check_release import audit_tree, audit_index


class ReleaseBoundaryTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def write(self, path, value="source\n"):
        target = self.root / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(value, encoding="utf-8")
        return target

    def test_accepts_source_and_empty_configuration_template(self):
        self.write("README.md", "# Project\n")
        self.write("backend/app/main.py", "app = None\n")
        self.write("backend/.env.example", "DASHSCOPE_API_KEY=\nMOCK_OPENAI=true\n")
        self.write("unity/Packages/manifest.json", '{"dependencies": {}}\n')
        self.assertEqual(audit_tree(self.root), [])

    def test_rejects_dataset_and_media_files_even_if_small(self):
        for path in ["backend/data/knowledge.json", "backend/items.csv", "backend/pengshi.dbf",
                     "backend/pengshi.dbt", "backend/data/vector.npy", "unity/Assets/model.fbx",
                     "unity/Assets/scene.bytes", "unity/Assets/image.png", "backend/voice.wav",
                     "archive.zip", "unity/Assets/private.unity", "backend/app/tour_texts/private.txt"]:
            with self.subTest(path=path):
                self.write(path)
                self.assertTrue(any(f.path == path for f in audit_tree(self.root)))
                (self.root / path).unlink()

    def test_rejects_real_environment_file(self):
        self.write("backend/.env", "MOCK_OPENAI=true\n")
        self.assertTrue(audit_tree(self.root))

    def test_rejects_python_named_payloads_in_private_runtime_directories(self):
        for path in ["backend/app/tour_texts/content.py", "backend/app/temp/uploads/audio.py",
                     "backend/app/temp/tts/cache.py", "backend/data/rows.py"]:
            with self.subTest(path=path):
                self.write(path, "rows = ['local content']\n")
                self.assertTrue(any(f.path == path for f in audit_tree(self.root)))
                (self.root / path).unlink()

    def test_rejects_content_hidden_inside_directory_marker(self):
        self.write("backend/app/tour_texts/.gitkeep", "private local narration\n")
        self.assertTrue(audit_tree(self.root))

    def test_rejects_populated_api_key_in_template(self):
        self.write("backend/.env.example", "DASHSCOPE_API_KEY=" + "sk-" + "a" * 32)
        self.assertTrue(audit_tree(self.root))

    def test_never_includes_secret_value_in_findings(self):
        secret = "sk-" + "b" * 32
        self.write("README.md", "example " + secret)
        findings = audit_tree(self.root)
        self.assertTrue(findings)
        self.assertNotIn(secret, repr(findings))

    def test_rejects_private_key(self):
        self.write("README.md", "-----BEGIN " + "PRIVATE KEY-----")
        self.assertTrue(audit_tree(self.root))

    def test_rejects_nonempty_platform_passcode_in_project_settings(self):
        self.write("unity/ProjectSettings/ProjectSettings.asset", "PlayerSettings:\n  ps4Passcode: " + "0" * 32 + "\n")
        self.assertTrue(audit_tree(self.root))

    def test_accepts_blank_platform_passcode_in_project_settings(self):
        self.write("unity/ProjectSettings/ProjectSettings.asset", "PlayerSettings:\n  ps4Passcode:\n  AndroidKeystoreName:\n")
        self.assertEqual(audit_tree(self.root), [])

    def test_rejects_binary_payload_disguised_as_source(self):
        p = self.write("backend/app/main.py")
        p.write_bytes(b"\x00\x01\x02")
        self.assertTrue(audit_tree(self.root))

    def test_rejects_large_payload_disguised_as_document(self):
        self.write("README.md", "a" * (2 * 1024 * 1024 + 1))
        self.assertTrue(audit_tree(self.root))

    def test_rejects_nested_repository(self):
        self.write("backend/.git/config")
        self.assertTrue(any("nested" in f.reason.lower() for f in audit_tree(self.root)))

    def test_rejects_symlink_to_outside_content(self):
        outside = self.write("private.csv")
        link = self.root / "README.md"
        try:
            link.symlink_to(outside)
        except OSError:
            self.skipTest("symlink creation requires additional Windows permissions")
        self.assertTrue(any(f.path == "README.md" for f in audit_tree(self.root)))

    def test_checks_staged_bytes_rather_than_clean_working_file(self):
        subprocess.run(["git", "init", "-q", str(self.root)], check=True)
        secret = "sk-" + "c" * 32
        self.write("README.md", secret)
        subprocess.run(["git", "-C", str(self.root), "add", "README.md"], check=True)
        self.write("README.md", "clean working copy\n")
        self.assertTrue(audit_index(self.root))

    def test_empty_runtime_markers_can_be_versioned(self):
        subprocess.run(["git", "init", "-q", str(self.root)], check=True)
        source = Path(__file__).resolve().parents[1] / ".gitignore"
        shutil.copyfile(source, self.root / ".gitignore")
        paths = "backend/app/temp/uploads/.gitkeep\nbackend/app/temp/tts/.gitkeep\n"
        result = subprocess.run(["git", "-C", str(self.root), "check-ignore", "--no-index", "--stdin"],
                                input=paths.encode(), capture_output=True)
        self.assertEqual(result.stdout, b"")

    def test_git_ignores_local_content_and_credentials(self):
        subprocess.run(["git", "init", "-q", str(self.root)], check=True)
        source = Path(__file__).resolve().parents[1] / ".gitignore"
        shutil.copyfile(source, self.root / ".gitignore")
        paths = ["backend/.env", "backend/data/items.json", "backend/pengshi_rag.dbf",
                 "backend/app/tour_texts/uavmodel.txt", "backend/app/temp/uploads/a.wav",
                 "unity/Assets/Scenes/Bootstrap/Bootstrap.unity", "unity/Assets/mesh/model.fbx",
                 "unity/Packages/com.unity.xr.picoxr/Runtime/PXR.cs"]
        result = subprocess.run(["git", "-C", str(self.root), "check-ignore", "--no-index", "--stdin"],
                                input=("\n".join(paths) + "\n").encode(), capture_output=True)
        self.assertEqual(set(result.stdout.decode().splitlines()), set(paths))


if __name__ == "__main__":
    unittest.main()
