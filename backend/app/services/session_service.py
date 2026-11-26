from __future__ import annotations

import json
import os
import time
import uuid
from dataclasses import dataclass, field
from importlib import import_module
from typing import Any

from app.config import settings


@dataclass
class SessionState:
    turns: list[dict[str, str]] = field(default_factory=list)
    updated_at: float = field(default_factory=time.time)


class SessionService:
    def __init__(self) -> None:
        self._sessions: dict[str, SessionState] = {}
        self._backend = os.getenv("SESSION_BACKEND", "memory").strip().lower()
        self._ttl_seconds = int(os.getenv("SESSION_TTL_SECONDS", "7200"))
        self._redis: Any | None = None
        if self._backend == "redis":
            try:
                redis_module = import_module("redis")
                redis_url = os.getenv("REDIS_URL", "redis://127.0.0.1:6379/0").strip()
                self._redis = redis_module.Redis.from_url(redis_url, decode_responses=True)
            except Exception:
                self._redis = None

    def _turns_key(self, session_id: str) -> str:
        return f"session:{session_id}:turns"

    def _can_use_redis(self) -> bool:
        return self._backend == "redis" and self._redis is not None

    def resolve_session_id(self, session_id: str | None) -> str:
        resolved = session_id.strip() if session_id else ""
        if not resolved:
            resolved = uuid.uuid4().hex
        if self._can_use_redis():
            # Keep key warm for TTL-based lifecycle management.
            self._redis.expire(self._turns_key(resolved), self._ttl_seconds)
        else:
            self._sessions.setdefault(resolved, SessionState())
        return resolved

    def history_for_prompt(self, session_id: str) -> list[dict[str, str]]:
        if self._can_use_redis():
            turns_key = self._turns_key(session_id)
            raw_items = self._redis.lrange(turns_key, 0, -1)
            self._redis.expire(turns_key, self._ttl_seconds)
            history: list[dict[str, str]] = []
            for item in raw_items:
                try:
                    parsed = json.loads(item)
                except json.JSONDecodeError:
                    continue
                if isinstance(parsed, dict) and "role" in parsed and "content" in parsed:
                    history.append({"role": str(parsed["role"]), "content": str(parsed["content"])})
            return history

        state = self._sessions.setdefault(session_id, SessionState())
        return list(state.turns)

    def append_turn(self, session_id: str, user_text: str, answer_text: str) -> None:
        max_messages = max(1, settings.session_max_turns) * 2
        if self._can_use_redis():
            turns_key = self._turns_key(session_id)
            user_payload = json.dumps({"role": "user", "content": user_text}, ensure_ascii=False)
            assistant_payload = json.dumps({"role": "assistant", "content": answer_text}, ensure_ascii=False)
            pipe = self._redis.pipeline(transaction=True)
            pipe.rpush(turns_key, user_payload, assistant_payload)
            pipe.ltrim(turns_key, -max_messages, -1)
            pipe.expire(turns_key, self._ttl_seconds)
            pipe.execute()
            return

        state = self._sessions.setdefault(session_id, SessionState())
        state.turns.append({"role": "user", "content": user_text})
        state.turns.append({"role": "assistant", "content": answer_text})
        state.turns = state.turns[-max_messages:]
        state.updated_at = time.time()


session_service = SessionService()
