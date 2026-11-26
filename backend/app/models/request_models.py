from __future__ import annotations

from typing import Any

from pydantic import BaseModel, Field


class ChatRequest(BaseModel):
    session_id: str | None = Field(default=None)
    user_text: str = Field(min_length=1)
    scene_context: dict[str, Any] = Field(default_factory=dict)
    client_meta: dict[str, Any] = Field(default_factory=dict)


class TtsRequest(BaseModel):
    text: str = Field(min_length=1)
    session_id: str | None = None


class TextAskRequest(ChatRequest):
    enable_tts: bool = True


class ClientEventRequest(BaseModel):
    event_name: str = Field(min_length=1)
    session_id: str | None = None
    detail_json: str | None = None
