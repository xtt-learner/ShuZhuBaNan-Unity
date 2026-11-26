from __future__ import annotations

import json
import time
import uuid
from pathlib import Path
from typing import Any

from fastapi import UploadFile

from app.config import settings
from app.utils.errors import AppError


class FileService:
    allowed_extensions = {".wav", ".mp3", ".m4a", ".aac", ".ogg", ".webm", ".flac"}

    @property
    def upload_dir(self) -> Path:
        return settings.temp_dir / "uploads"

    @property
    def tts_dir(self) -> Path:
        return settings.temp_dir / "tts"

    def ensure_directories(self) -> None:
        self.upload_dir.mkdir(parents=True, exist_ok=True)
        self.tts_dir.mkdir(parents=True, exist_ok=True)

    async def save_upload(self, upload: UploadFile) -> Path:
        self.ensure_directories()
        suffix = Path(upload.filename or "").suffix.lower() or ".wav"
        if suffix not in self.allowed_extensions:
            raise AppError(
                status_code=400,
                code="unsupported_audio_format",
                message=f"Unsupported audio format: {suffix}",
                details={"allowed_extensions": sorted(self.allowed_extensions)},
            )

        max_bytes = settings.max_upload_mb * 1024 * 1024
        target = self.upload_dir / f"{int(time.time())}_{uuid.uuid4().hex}{suffix}"
        written = 0

        with target.open("wb") as output:
            while True:
                chunk = await upload.read(1024 * 1024)
                if not chunk:
                    break
                written += len(chunk)
                if written > max_bytes:
                    target.unlink(missing_ok=True)
                    raise AppError(
                        status_code=413,
                        code="audio_too_large",
                        message=f"Audio upload exceeds {settings.max_upload_mb} MB.",
                    )
                output.write(chunk)

        if written == 0:
            target.unlink(missing_ok=True)
            raise AppError(
                status_code=400,
                code="empty_audio",
                message="Uploaded audio file is empty.",
            )

        return target

    def new_tts_path(self) -> Path:
        self.ensure_directories()
        return self.tts_dir / f"{int(time.time())}_{uuid.uuid4().hex}.wav"

    def public_temp_url(self, path: Path) -> str:
        relative = path.relative_to(settings.temp_dir).as_posix()
        if settings.public_base_url:
            return f"{settings.public_base_url.rstrip('/')}/temp/{relative}"
        return f"/temp/{relative}"

    def parse_scene_context(self, raw: str | None) -> dict[str, Any]:
        if not raw:
            return {}
        try:
            value = json.loads(raw)
        except json.JSONDecodeError as exc:
            raise AppError(
                status_code=400,
                code="invalid_scene_context",
                message="scene_context must be valid JSON.",
                details=str(exc),
            ) from exc
        if not isinstance(value, dict):
            raise AppError(
                status_code=400,
                code="invalid_scene_context",
                message="scene_context must be a JSON object.",
            )
        return value

    def cleanup_old_files(self, older_than_seconds: int = 86400) -> int:
        now = time.time()
        removed = 0
        for folder in (self.upload_dir, self.tts_dir):
            if not folder.exists():
                continue
            for path in folder.iterdir():
                if path.is_file() and now - path.stat().st_mtime > older_than_seconds:
                    path.unlink(missing_ok=True)
                    removed += 1
        return removed


file_service = FileService()
