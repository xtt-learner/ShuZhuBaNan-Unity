from __future__ import annotations

import time
import logging

from fastapi import APIRouter, File, Form, UploadFile
from starlette.concurrency import run_in_threadpool

from app.models.response_models import Meta, SttResponse
from app.services.file_service import file_service
from app.services.session_service import session_service
from app.services.stt_service import stt_service

router = APIRouter(tags=["stt"])
logger = logging.getLogger("digital_twin.stt")


@router.post("/stt", response_model=SttResponse)
async def transcribe_audio(
    audio: UploadFile = File(...),
    session_id: str | None = Form(default=None),
) -> SttResponse:
    start = time.perf_counter()
    resolved_session_id = session_service.resolve_session_id(session_id)
    saved_audio = await file_service.save_upload(audio)
    logger.info(
        "stt_start session_id=%s filename=%s saved=%s bytes=%s",
        resolved_session_id,
        audio.filename,
        saved_audio,
        saved_audio.stat().st_size,
    )
    text = await run_in_threadpool(stt_service.transcribe, saved_audio)
    duration_ms = int((time.perf_counter() - start) * 1000)
    logger.info(
        "stt_done session_id=%s duration_ms=%s text=%s",
        resolved_session_id,
        duration_ms,
        text,
    )
    return SttResponse(
        text=text,
        session_id=resolved_session_id,
        meta=Meta(duration_ms=duration_ms),
    )
