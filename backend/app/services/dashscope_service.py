from __future__ import annotations

import importlib
import logging
import wave
from pathlib import Path
from types import ModuleType

from app.utils.errors import AppError

logger = logging.getLogger("digital_twin.dashscope")


class DashScopeService:
    def _load_com(self) -> ModuleType:
        try:
            return importlib.import_module("com")
        except ModuleNotFoundError as exc:
            raise AppError(
                status_code=500,
                code="dashscope_dependency_missing",
                message="DashScope dependency is missing. Run: pip install -r requirements.txt",
                details=str(exc),
            ) from exc
        except Exception as exc:
            raise AppError(
                status_code=500,
                code="dashscope_adapter_import_failed",
                message="Failed to import backend/com.py.",
                details=str(exc),
            ) from exc

    def transcribe_wav(self, audio_path: Path) -> str:
        pcm = self._read_pcm16_mono_16k(audio_path)
        com = self._load_com()
        try:
            logger.info("dashscope_stt_start audio=%s pcm_bytes=%s", audio_path, len(pcm))
            text = com.audio_to_text(pcm)
        except Exception as exc:
            raise AppError(
                status_code=502,
                code="dashscope_stt_error",
                message="DashScope STT request failed.",
                details=str(exc),
            ) from exc

        text = (text or "").strip()
        if not text:
            raise AppError(502, "empty_stt_result", "DashScope STT returned empty text.")
        logger.info("dashscope_stt_text audio=%s text=%s", audio_path, text)
        return text

    def chat(self, messages: list[dict[str, str]]) -> str:
        com = self._load_com()
        try:
            logger.info("dashscope_chat_start messages=%s", len(messages))
            if hasattr(com, "llm_chat_messages"):
                answer = com.llm_chat_messages(messages)
            else:
                answer = com.llm_chat(self._messages_to_prompt(messages))
        except Exception as exc:
            raise AppError(
                status_code=502,
                code="dashscope_chat_error",
                message="DashScope chat request failed.",
                details=str(exc),
            ) from exc

        answer = (answer or "").strip()
        if not answer:
            raise AppError(502, "empty_chat_result", "DashScope chat returned empty answer.")
        logger.info("dashscope_chat_answer text=%s", answer)
        return answer

    def synthesize_to_file(self, text: str, target: Path) -> Path:
        com = self._load_com()
        try:
            logger.info("dashscope_tts_start target=%s text=%s", target, text)
            audio_data = com.text_to_audio_bytes(text)
        except Exception as exc:
            target.unlink(missing_ok=True)
            raise AppError(
                status_code=502,
                code="dashscope_tts_error",
                message="DashScope TTS request failed.",
                details=str(exc),
            ) from exc

        if not audio_data:
            target.unlink(missing_ok=True)
            raise AppError(502, "empty_tts_result", "DashScope TTS returned empty audio.")

        target.write_bytes(audio_data)
        logger.info("dashscope_tts_done target=%s bytes=%s", target, target.stat().st_size)
        return target

    def _read_pcm16_mono_16k(self, audio_path: Path) -> bytes:
        try:
            with wave.open(str(audio_path), "rb") as wav:
                channels = wav.getnchannels()
                sample_width = wav.getsampwidth()
                frame_rate = wav.getframerate()
                frames = wav.readframes(wav.getnframes())
        except wave.Error as exc:
            raise AppError(
                status_code=400,
                code="unsupported_audio_format",
                message="DashScope STT adapter currently expects WAV audio from Unity.",
                details=str(exc),
            ) from exc

        if sample_width != 2:
            raise AppError(400, "unsupported_audio_format", "Expected 16-bit PCM WAV audio.")
        if frame_rate != 16000:
            raise AppError(400, "unsupported_audio_format", f"Expected 16000 Hz WAV audio, got {frame_rate} Hz.")
        if channels == 1:
            return frames
        if channels < 1:
            raise AppError(400, "unsupported_audio_format", "WAV audio has no channels.")

        return b"".join(frames[index : index + 2] for index in range(0, len(frames), channels * 2))

    def _messages_to_prompt(self, messages: list[dict[str, str]]) -> str:
        lines = []
        for message in messages:
            role = message.get("role", "user")
            content = message.get("content", "")
            lines.append(f"{role}: {content}")
        return "\n".join(lines)


dashscope_service = DashScopeService()
