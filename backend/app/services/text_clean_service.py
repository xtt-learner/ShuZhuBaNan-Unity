from __future__ import annotations

import re


class TextCleanService:
    # Common filler words from speech transcription.
    _filler_words = (
        "嗯",
        "啊",
        "额",
        "呃",
        "那个",
        "就是",
        "然后",
    )

    def normalize(self, text: str) -> str:
        s = (text or "").strip()
        if not s:
            return ""

        # Normalize whitespace and punctuation symbols.
        s = re.sub(r"\s+", " ", s)
        s = s.replace(",", "，").replace("?", "？").replace("!", "！").replace(";", "；")

        # Remove common spoken filler words.
        for filler in self._filler_words:
            s = s.replace(filler, "")

        # Collapse repeated short fragments, e.g. "彭氏民居民居" -> "彭氏民居".
        s = re.sub(r"(.{2,8})\1+", r"\1", s)

        # Deduplicate consecutive punctuation.
        s = re.sub(r"[，。！？；]{2,}", lambda m: m.group(0)[0], s)

        return s.strip()


text_clean_service = TextCleanService()
