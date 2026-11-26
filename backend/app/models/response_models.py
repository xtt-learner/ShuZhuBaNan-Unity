from __future__ import annotations

from typing import Any

from pydantic import BaseModel, Field


class Meta(BaseModel):
    duration_ms: int | None = None
    extra: dict[str, Any] = Field(default_factory=dict)


class SttResponse(BaseModel):
    success: bool = True
    text: str
    session_id: str
    meta: Meta = Field(default_factory=Meta)


class ChatResponse(BaseModel):
    success: bool = True
    answer_text: str
    session_id: str


class TtsResponse(BaseModel):
    success: bool = True
    audio_url: str
    session_id: str
    mime_type: str = "audio/wav"


class AskByAudioResponse(BaseModel):
    success: bool = True
    user_text: str
    answer_text: str
    session_id: str
    audio_url: str | None = None
    mime_type: str | None = None
    command: dict[str, Any] | None = None
    meta: Meta = Field(default_factory=Meta)
