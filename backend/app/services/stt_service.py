from __future__ import annotations

import logging
from pathlib import Path

from app.config import settings
from app.services.dashscope_service import dashscope_service
from app.utils.errors import AppError

logger = logging.getLogger("digital_twin.stt_service")


class SttService:
    def transcribe(self, audio_path: Path) -> str:
        if settings.mock_openai:
            mock_text = "这是一个本地模拟的语音转写结果。"
            logger.info("mock_stt_text audio=%s text=%s", audio_path, mock_text)
            return mock_text

        logger.info(
            "real_stt_start provider=dashscope model=%s audio=%s bytes=%s",
            settings.dashscope_asr_model,
            audio_path,
            audio_path.stat().st_size,
        )
        text = dashscope_service.transcribe_wav(audio_path)
        if not text:
            raise AppError(502, "empty_stt_result", "STT returned empty text.")

        logger.info(
            "real_stt_text provider=dashscope model=%s audio=%s text=%s",
            settings.dashscope_asr_model,
            audio_path,
            text,
        )
        return text


stt_service = SttService()
