from __future__ import annotations

import time
import logging

from fastapi import APIRouter, File, Form, UploadFile
from starlette.concurrency import run_in_threadpool

from app.models.response_models import AskByAudioResponse, Meta
from app.services.chat_service import chat_service
from app.services.command_service import command_service
from app.services.file_service import file_service
from app.services.session_service import session_service
from app.services.stt_service import stt_service
from app.services.text_clean_service import text_clean_service
from app.services.tts_service import tts_service
from app.utils.errors import AppError

router = APIRouter(tags=["ask-by-audio"])
logger = logging.getLogger("digital_twin.ask_by_audio")


@router.post("/ask-by-audio", response_model=AskByAudioResponse)
async def ask_by_audio(
    audio: UploadFile = File(...),
    session_id: str | None = Form(default=None),
    scene_context: str | None = Form(default=None),
    enable_tts: bool = Form(default=True),
) -> AskByAudioResponse:
    start = time.perf_counter()
    resolved_session_id = session_service.resolve_session_id(session_id)
    context = file_service.parse_scene_context(scene_context)
    saved_audio = await file_service.save_upload(audio)
    logger.info(
        "ask_by_audio_start session_id=%s filename=%s saved=%s bytes=%s enable_tts=%s scene_context=%s",
        resolved_session_id,
        audio.filename,
        saved_audio,
        saved_audio.stat().st_size,
        enable_tts,
        context,
    )

    user_text = await run_in_threadpool(stt_service.transcribe, saved_audio)
    normalized_user_text = text_clean_service.normalize(user_text)
    logger.info(
        "ask_by_audio_stt_done session_id=%s user_text=%s normalized_user_text=%s",
        resolved_session_id,
        user_text,
        normalized_user_text,
    )
    command = command_service.detect(normalized_user_text or user_text, context)
    if command:
        logger.info("ask_by_audio_command_detected session_id=%s command=%s", resolved_session_id, command)
        answer_text = command_service.response_text(command)
    else:
        answer_text = await run_in_threadpool(
            chat_service.answer,
            resolved_session_id,
            normalized_user_text,
            context,
            {"entrypoint": "ask-by-audio"},
        )
    session_service.append_turn(resolved_session_id, normalized_user_text, answer_text)
    logger.info("ask_by_audio_chat_done session_id=%s answer_text=%s", resolved_session_id, answer_text)

    audio_url = None
    mime_type = None
    meta_extra = {}
    if enable_tts:
        try:
            audio_path = await run_in_threadpool(tts_service.synthesize_to_file, answer_text)
            audio_url = tts_service.audio_url(audio_path)
            mime_type = "audio/wav"
            logger.info("ask_by_audio_tts_done session_id=%s audio_url=%s path=%s", resolved_session_id, audio_url, audio_path)
        except AppError as exc:
            meta_extra["tts_error"] = {
                "code": exc.code,
                "message": exc.message,
                "details": exc.details,
            }
            logger.warning(
                "ask_by_audio_tts_failed session_id=%s code=%s message=%s details=%s",
                resolved_session_id,
                exc.code,
                exc.message,
                exc.details,
            )
        except Exception as exc:
            meta_extra["tts_error"] = {
                "code": "tts_error",
                "message": "TTS failed, returning text-only response.",
                "details": str(exc),
            }
            logger.warning("ask_by_audio_tts_failed session_id=%s error=%s", resolved_session_id, exc)

    duration_ms = int((time.perf_counter() - start) * 1000)
    logger.info("ask_by_audio_done session_id=%s duration_ms=%s", resolved_session_id, duration_ms)
    return AskByAudioResponse(
        user_text=normalized_user_text,
        answer_text=answer_text,
        session_id=resolved_session_id,
        audio_url=audio_url,
        mime_type=mime_type,
        command=command,
        meta=Meta(duration_ms=duration_ms, extra=meta_extra),
    )
