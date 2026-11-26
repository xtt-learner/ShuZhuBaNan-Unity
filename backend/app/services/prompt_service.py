from __future__ import annotations

import json
from typing import Any


class PromptService:
    system_prompt = (
        "你是彭氏民居 VR 展馆讲解助手。回答要简洁、自然、适合语音播报。"
        "优先结合当前展品上下文回答；不知道时直接说明不知道，不要编造。"
        "如果用户表达控制意图，例如退出、传送、巡游，不要重复机械指令，只用一句话确认即可。"
    )

    def build_messages(
        self,
        user_text: str,
        scene_context: dict[str, Any],
        history: list[dict[str, str]],
        rag_hits: list[dict[str, Any]] | None = None,
    ) -> list[dict[str, str]]:
        messages: list[dict[str, str]] = [{"role": "system", "content": self.system_prompt}]

        if scene_context:
            scene_json = json.dumps(scene_context, ensure_ascii=False)
            messages.append(
                {
                    "role": "system",
                    "content": f"当前 VR 场景上下文 JSON：{scene_json}",
                }
            )

        rag_lines: list[str] = []
        for idx, hit in enumerate(rag_hits or [], start=1):
            rag_lines.append(
                f"{idx}. [id={hit.get('id')} title={hit.get('title')} score={hit.get('score')}] "
                f"{hit.get('snippet')}"
            )
        if rag_lines:
            messages.append(
                {
                    "role": "system",
                    "content": "检索到的展品资料片段（按相关度排序）：\n" + "\n".join(rag_lines),
                }
            )
        else:
            messages.append(
                {
                    "role": "system",
                    "content": "未检索到高置信资料；若缺少依据，请明确说明需要更多展品信息。",
                }
            )

        messages.extend(history)
        messages.append({"role": "user", "content": user_text})
        return messages


prompt_service = PromptService()
