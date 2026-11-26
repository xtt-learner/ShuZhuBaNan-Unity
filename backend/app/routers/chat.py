from __future__ import annotations

import logging

from fastapi import APIRouter
from starlette.concurrency import run_in_threadpool

from app.models.request_models import ChatRequest
from app.models.response_models import ChatResponse
from app.services.chat_service import chat_service
from app.services.session_service import session_service
from app.services.text_clean_service import text_clean_service

router = APIRouter(tags=["chat"])
logger = logging.getLogger("digital_twin.chat")


@router.post("/chat", response_model=ChatResponse)
async def chat(request: ChatRequest) -> ChatResponse:
    session_id = session_service.resolve_session_id(request.session_id)
    normalized_user_text = text_clean_service.normalize(request.user_text)
    logger.info(
        "chat_start session_id=%s user_text=%s normalized_user_text=%s scene_context=%s",
        session_id,
        request.user_text,
        normalized_user_text,
        request.scene_context,
    )
    answer = await run_in_threadpool(
        chat_service.answer,
        session_id,
        normalized_user_text,
        request.scene_context,
        request.client_meta,
    )
    session_service.append_turn(session_id, normalized_user_text, answer)
    logger.info("chat_done session_id=%s answer_text=%s", session_id, answer)
    return ChatResponse(answer_text=answer, session_id=session_id)
