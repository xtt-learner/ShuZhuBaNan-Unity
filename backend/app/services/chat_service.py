from __future__ import annotations

from typing import Any

from app.config import settings
from app.services.dashscope_service import dashscope_service
from app.services.prompt_service import prompt_service
from app.services.rag_service import rag_service
from app.services.session_service import session_service
from app.services.tour_narration_service import tour_narration_service
from app.utils.errors import AppError


class ChatService:
    def answer(
        self,
        session_id: str,
        user_text: str,
        scene_context: dict[str, Any],
        client_meta: dict[str, Any] | None = None,
    ) -> str:
        _ = client_meta

        scene_intro = self._scene_intro_from_tour_text(user_text, scene_context)
        if scene_intro:
            return scene_intro

        if settings.mock_openai:
            exhibit_name = scene_context.get("exhibit_name") or scene_context.get("exhibitName")
            if exhibit_name:
                return f"你正在查看的是{exhibit_name}。这是一个本地模拟回答，正式环境会由模型生成讲解。"
            return "这是一个本地模拟回答，正式环境会由模型生成 VR 展馆讲解。"

        history = session_service.history_for_prompt(session_id)
        rag_hits = rag_service.retrieve(user_text, scene_context)
        messages = prompt_service.build_messages(
            user_text,
            scene_context,
            history,
            rag_hits=[
                {
                    "id": hit.id,
                    "title": hit.title,
                    "score": round(hit.score, 4),
                    "snippet": hit.snippet,
                }
                for hit in rag_hits
            ],
        )
        return dashscope_service.chat(messages)

    def _scene_intro_from_tour_text(self, user_text: str, scene_context: dict[str, Any]) -> str | None:
        normalized = self._normalize(user_text)
        if not any(keyword in normalized for keyword in ("介绍", "讲解", "讲讲", "说明")):
            return None

        if not any(keyword in normalized for keyword in ("场景", "展馆", "展厅", "这里", "当前")):
            return None

        scene_name = scene_context.get("scene_name") or scene_context.get("sceneName") or scene_context.get("current_scene")
        if not scene_name:
            return None

        try:
            return tour_narration_service.read_scene_text(scene_name)
        except AppError:
            return None

    def _normalize(self, value: str) -> str:
        return (value or "").replace(" ", "").replace("，", "").replace("。", "").lower()


chat_service = ChatService()
