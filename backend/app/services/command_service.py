from __future__ import annotations

import re
from typing import Any


class CommandService:
    """Rule-based command detection for scene control.

    Keep this conservative: only explicit movement verbs become navigation.
    Explanation requests such as "介绍一下这个场景" must stay as chat.
    """

    highlight_tour_keywords = (
        "\u56db\u5408\u9662\u7ed3\u6784",
        "\u9ad8\u4eae\u64ad\u62a5",
        "\u9ad8\u4eae\u8bb2\u89e3",
        "\u7ed3\u6784\u9ad8\u4eae",
    )

    structure_label_show_verbs = (
        "\u5c55\u793a",
        "\u663e\u793a",
        "\u6253\u5f00",
        "\u770b\u4e00\u4e0b",
        "\u770b\u4e00\u770b",
        "show",
        "display",
    )
    structure_label_hide_verbs = (
        "\u9690\u85cf",
        "\u5173\u95ed",
        "\u6536\u8d77",
        "\u53d6\u6d88\u5c55\u793a",
        "hide",
        "close",
    )
    structure_label_terms = (
        "\u5c55\u9986\u548c\u573a\u666f\u7684\u7ed3\u6784",
        "\u5c55\u9986\u548c\u573a\u666f\u7ed3\u6784",
        "\u5c55\u9986\u7ed3\u6784",
        "\u573a\u666f\u7ed3\u6784",
        "\u5c55\u9986\u4f4d\u7f6e",
        "\u573a\u666f\u6807\u7b7e",
        "\u5c55\u9986\u6807\u7b7e",
        "\u4f4d\u7f6e\u6807\u7b7e",
        "\u6807\u7b7e",
        "label",
        "labels",
    )

    known_navigation_targets: tuple[tuple[str, tuple[str, ...]], ...] = (
        (
            "\u5c4b\u5b50 Mesh \u573a\u666f",
            (
                "\u5c4b\u5b50",
                "\u5c4b\u5b50\u573a\u666f",
                "\u5c4b\u5b50\u6a21\u578b",
                "\u5c4b\u5b50\u4e00",
                "\u623f\u5b50",
                "\u4ea4\u4e92\u573a\u666f",
                "\u4ea4\u4e92",
                "\u5c4b\u5b50\u4ea4\u4e92\u573a\u666f",
                "mesh\u4ea4\u4e92\u573a\u666f",
                "\u7f51\u683c\u573a\u666f",
                "\u7f51\u683c\u6a21\u578b",
                "mesh",
                "mesh\u573a\u666f",
                "mesh\u6a21\u578b",
                "wuzi",
                "\u4e94\u5b50",
                "picotemplate_wuzi",
            ),
        ),
        ("西侧展厅", ("西侧展厅", "西侧展", "西展厅", "西边展厅", "西厅")),
        ("前门大厅", ("前门大厅", "前门大庭", "千门大厅", "前门厅", "qianmendating")),
        ("主模型", ("主模型", "uavmodel", "无人机模型", "无人机展厅", "无人机场景")),
        ("后院主厅", ("后院主厅", "后院主庭", "houyuanzhuting", "后院大厅")),
        ("主院子", ("主院子", "大院子", "中央院子", "zhuyuanzi", "zhuyvanzi", "zhuyanzi")),
        ("展示物品", ("展示物品", "展示品", "展品", "这个展品", "这个物品")),
        ("窗棂", ("窗棂", "窗花", "五彩雕花窗窗棂", "雕花窗窗棂")),
    )

    exit_keywords = ("退出系统", "退出应用", "关闭应用", "关闭程序", "结束程序", "退出vr")
    stop_tour_keywords = ("停止导览", "停止讲解", "停止巡游", "停下导览", "停下巡游", "不用逛了", "暂停导览", "结束导览")
    start_tour_keywords = (
        "带我逛",
        "逛一逛",
        "转一转",
        "转转",
        "带我转",
        "带我转一转",
        "展馆里转一转",
        "在展馆里转一转",
        "带我在展馆里转一转",
        "带我转转这个展馆",
        "开始巡游",
        "带我巡游",
        "场景巡游",
        "开始导览",
        "自动导览",
        "带我参观",
        "参观一下",
        "游览一下",
        "绕一圈",
        "绕场景",
        "浏览展馆",
    )

    navigation_patterns = (
        r"(?:带我去|带我到|导航到|传送到|传送去|去到|回到|返回到|我要去|我想去|我想回到|我想回|去看看|过去看看|带我看看)(.+)",
        r"(?:去|到|回)(西侧展厅|西侧展|西展厅|前门大厅|前门大庭|千门大厅|主模型|uavmodel|无人机模型|无人机展厅|无人机场景|后院主厅|后院主庭|houyuanzhuting|后院大厅|主院子|大院子|中央院子|zhuyuanzi|zhuyvanzi|zhuyanzi|展示物品|展品|窗棂|五彩雕花窗窗棂)",
    )

    explanation_keywords = ("介绍", "讲解", "讲讲", "说明", "这个场景", "这个展馆", "这个展厅")

    navigation_intent_keywords = (
        "\u53bb",
        "\u5230",
        "\u524d\u5f80",
        "\u8fdb\u5165",
        "\u6253\u5f00",
        "\u5207\u6362",
        "\u8df3\u8f6c",
        "\u5bfc\u822a",
        "\u5e26\u6211\u53bb",
        "\u8def\u7531",
        "go",
        "open",
        "switch",
        "navigate",
    )

    def detect(self, user_text: str, scene_context: dict[str, Any]) -> dict[str, Any] | None:
        normalized_text = self._normalize(user_text)
        if not normalized_text:
            return None

        normalized_text = self._collapse_stt_repetition(normalized_text)

        if self._is_highlight_tour_request(user_text, normalized_text):
            return {
                "type": "start_highlight_tour",
                "params": {
                    "target_name": "\u56db\u5408\u9662\u7ed3\u6784",
                    "target_type": "highlight_tour",
                },
                "confidence": 0.94,
            }

        if self._is_structure_label_request(normalized_text, self.structure_label_hide_verbs):
            return {
                "type": "hide_scene_structure_labels",
                "params": {
                    "target_name": "uavmodel",
                    "target_type": "scene_structure_labels",
                },
                "confidence": 0.92,
            }

        if self._is_structure_label_request(normalized_text, self.structure_label_show_verbs):
            return {
                "type": "show_scene_structure_labels",
                "params": {
                    "target_name": "uavmodel",
                    "target_type": "scene_structure_labels",
                },
                "confidence": 0.93,
            }

        if self._contains_any(normalized_text, self.exit_keywords):
            return {"type": "exit_app", "params": {}, "confidence": 0.95}

        if self._contains_any(normalized_text, self.stop_tour_keywords):
            return {"type": "stop_tour", "params": {}, "confidence": 0.9}

        if self._contains_any(normalized_text, self.start_tour_keywords):
            return {
                "type": "start_tour",
                "params": {
                    "route_id": scene_context.get("route_id") or "default",
                    "speed": 1.0,
                    "radius": 3.0,
                    "duration_seconds": 18.0,
                },
                "confidence": 0.9,
            }

        if self._looks_like_explanation(normalized_text):
            return None

        known_route_target = self._find_known_route_request(normalized_text)
        if known_route_target:
            return {
                "type": "navigate_to",
                "params": {
                    "target_name": known_route_target,
                    "target_type": "scene",
                },
                "confidence": 0.92,
            }

        navigation_target = self._extract_navigation_target(user_text)
        if navigation_target:
            return {
                "type": "navigate_to",
                "params": {
                    "target_name": navigation_target,
                    "target_type": "any",
                },
                "confidence": 0.9 if self._find_known_navigation_target(navigation_target) else 0.86,
            }

        return None

    def response_text(self, command: dict[str, Any]) -> str:
        command_type = command.get("type")
        params = command.get("params") or {}

        if command_type == "navigate_to":
            target_name = params.get("target_name") or "目标位置"
            return f"好的，正在带你去{target_name}。"
        if command_type == "exit_app":
            return "好的，正在退出系统。"
        if command_type == "start_tour":
            return "好的，我带你开始巡游。"
        if command_type == "start_highlight_tour":
            return "\u597d\u7684\uff0c\u6b63\u5728\u4e3a\u4f60\u5c55\u793a\u56db\u5408\u9662\u7ed3\u6784\u9ad8\u4eae\u8bb2\u89e3\u3002"
        if command_type == "show_scene_structure_labels":
            return "\u597d\u7684\uff0c\u6b63\u5728\u4e3a\u4f60\u5c55\u793a\u5c55\u9986\u548c\u573a\u666f\u7ed3\u6784\u6807\u7b7e\u3002"
        if command_type == "hide_scene_structure_labels":
            return "\u597d\u7684\uff0c\u5df2\u9690\u85cf\u5c55\u9986\u548c\u573a\u666f\u7ed3\u6784\u6807\u7b7e\u3002"
        if command_type == "stop_tour":
            return "好的，已停止巡游。"
        return "好的。"

    def _extract_navigation_target(self, user_text: str) -> str | None:
        raw = (user_text or "").strip()
        if not raw:
            return None

        for pattern in self.navigation_patterns:
            match = re.search(pattern, raw)
            if not match:
                continue

            target = self._clean_target(match.group(1))
            known_target = self._find_known_navigation_target(target)
            if known_target:
                return known_target
            if target and not self._looks_like_explanation(self._normalize(target)):
                return target

        return None

    def _find_known_navigation_target(self, value: str) -> str | None:
        text = self._normalize(value)
        for canonical, aliases in self.known_navigation_targets:
            if any(self._normalize(alias) in text for alias in aliases):
                return canonical
        return None

    def _find_known_route_request(self, normalized_text: str) -> str | None:
        if not self._contains_any(normalized_text, self.navigation_intent_keywords):
            return None

        return self._find_known_navigation_target(normalized_text)

    def _looks_like_explanation(self, normalized_text: str) -> bool:
        return self._contains_any(normalized_text, self.explanation_keywords) and not self._contains_any(
            normalized_text,
            ("去", "到", "回", "传送", "导航"),
        )

    def _is_highlight_tour_request(self, user_text: str, normalized_text: str) -> bool:
        raw_text = user_text or ""
        normalized_raw = normalized_text or self._normalize(raw_text)
        return self._contains_any(normalized_raw, self.highlight_tour_keywords)

    def _is_structure_label_request(self, normalized_text: str, verbs: tuple[str, ...]) -> bool:
        return self._contains_any(normalized_text, verbs) and self._contains_any(
            normalized_text,
            self.structure_label_terms,
        )

    def _contains_any(self, normalized_value: str, keywords: tuple[str, ...]) -> bool:
        return any(self._normalize(keyword) in normalized_value for keyword in keywords)

    def _clean_target(self, value: str) -> str:
        target = (value or "").strip()
        target = re.sub(r"[，。！？、,.!?;:'\"()\[\]{}<>]+$", "", target).strip()
        target = re.sub(r"^(一下|一下子|这个|那个|这里|那里|给我|帮我)", "", target).strip()
        target = re.sub(r"(可以吗|行吗|好吗|好不好|谢谢|呢|吧)$", "", target).strip()
        return target

    def _normalize(self, value: str) -> str:
        value = (value or "").lower()
        return re.sub(r"[\s，。！？、,.!?;:'\"()\[\]{}<>]+", "", value)

    def _collapse_stt_repetition(self, normalized_text: str) -> str:
        text = normalized_text or ""
        for size in range(6, 1, -1):
            pattern = re.compile(rf"(.{{{size}}})\1+")
            previous = None
            while previous != text:
                previous = text
                text = pattern.sub(r"\1", text)

        return re.sub(r"(.)\1{2,}", r"\1", text)


command_service = CommandService()
