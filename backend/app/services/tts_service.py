from __future__ import annotations

from pathlib import Path

from app.config import settings
from app.services.dashscope_service import dashscope_service
from app.services.file_service import file_service
from app.utils.errors import AppError


class TtsService:
    def synthesize_to_file(self, text: str) -> Path:
        target = file_service.new_tts_path()

        if settings.mock_openai:
            # Tiny placeholder file for endpoint wiring tests. Use real DashScope TTS
            # before validating playback quality inside Unity.
            target.write_bytes(b"MOCK_TTS_AUDIO")
            return target

        dashscope_service.synthesize_to_file(text, target)

        if not target.exists() or target.stat().st_size == 0:
            raise AppError(502, "empty_tts_result", "TTS generated an empty audio file.")
        return target

    def audio_url(self, path: Path) -> str:
        return file_service.public_temp_url(path)


tts_service = TtsService()
