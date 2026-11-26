from __future__ import annotations

from fastapi import APIRouter

from app.config import settings

router = APIRouter(tags=["health"])


@router.get("/health")
def health_check() -> dict[str, object]:
    return {
        "success": True,
        "status": "ok",
        "service": settings.app_name,
        "mock_openai": settings.mock_openai,
    }
