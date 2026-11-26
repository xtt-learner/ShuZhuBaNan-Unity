from __future__ import annotations

import logging

from fastapi import APIRouter

from app.models.request_models import ClientEventRequest
from app.services.session_service import session_service

router = APIRouter(tags=["client-event"])
logger = logging.getLogger("digital_twin.client_event")


@router.post("/client-event")
def client_event(request: ClientEventRequest) -> dict[str, object]:
    session_id = session_service.resolve_session_id(request.session_id)
    logger.info(
        "client_event event=%s session_id=%s detail=%s",
        request.event_name,
        session_id,
        request.detail_json or "{}",
    )
    return {"success": True, "session_id": session_id}
