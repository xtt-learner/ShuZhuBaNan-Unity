from __future__ import annotations

import re
from pathlib import Path

from app.config import settings
from app.utils.errors import AppError


class TourNarrationService:
    def __init__(self, root_dir: Path) -> None:
        self.root_dir = root_dir

    def read_scene_text(self, scene_name: str) -> str:
        safe_scene_name = self._safe_scene_name(scene_name)
        path = self.root_dir / f"{safe_scene_name}.txt"
        if not path.exists():
            raise AppError(
                404,
                "tour_text_not_found",
                "Tour narration text file was not found.",
                str(path),
            )

        text = path.read_text(encoding="utf-8-sig").strip()
        if not text:
            raise AppError(
                400,
                "empty_tour_text",
                "Tour narration text file is empty.",
                str(path),
            )

        return text

    def ensure_directory(self) -> None:
        self.root_dir.mkdir(parents=True, exist_ok=True)

    def _safe_scene_name(self, scene_name: str) -> str:
        value = (scene_name or "").strip()
        if not value:
            raise AppError(400, "empty_scene_name", "scene_name is required.")

        if not re.fullmatch(r"[A-Za-z0-9_\-]+", value):
            raise AppError(
                400,
                "invalid_scene_name",
                "scene_name can only contain letters, numbers, underscore, and hyphen.",
                value,
            )

        return value


tour_narration_service = TourNarrationService(settings.tour_text_dir)
