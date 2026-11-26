from __future__ import annotations

import logging

from pydantic import BaseModel, Field
from fastapi import APIRouter
from starlette.concurrency import run_in_threadpool

from app.models.response_models import TtsResponse
from app.services.session_service import session_service
from app.services.tour_narration_service import tour_narration_service
from app.services.tts_service import tts_service

router = APIRouter(tags=["tour-narration"])
logger = logging.getLogger("digital_twin.tour_narration")


class TourNarrationTtsRequest(BaseModel):
    scene_name: str = Field(min_length=1)
    session_id: str | None = None


@router.post("/tour-narration/tts", response_model=TtsResponse)
async def synthesize_tour_narration(request: TourNarrationTtsRequest) -> TtsResponse:
    session_id = session_service.resolve_session_id(request.session_id)
    text = await run_in_threadpool(tour_narration_service.read_scene_text, request.scene_name)
    logger.info("tour_narration_tts_start session_id=%s scene_name=%s chars=%s", session_id, request.scene_name, len(text))
    audio_path = await run_in_threadpool(tts_service.synthesize_to_file, text)
    audio_url = tts_service.audio_url(audio_path)
    logger.info("tour_narration_tts_done session_id=%s scene_name=%s audio_url=%s path=%s", session_id, request.scene_name, audio_url, audio_path)
    return TtsResponse(audio_url=audio_url, session_id=session_id)
