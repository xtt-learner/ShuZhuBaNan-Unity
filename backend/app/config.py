from __future__ import annotations

import os
from dataclasses import dataclass
from pathlib import Path


def _load_dotenv(path: Path) -> None:
    if not path.exists():
        return

    for raw_line in path.read_text(encoding="utf-8-sig").splitlines():
        line = raw_line.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        key = key.strip()
        value = value.strip().strip('"').strip("'")
        if not os.environ.get(key):
            os.environ[key] = value


def _bool_env(name: str, default: bool = False) -> bool:
    value = os.getenv(name)
    if value is None:
        return default
    return value.lower() in {"1", "true", "yes", "on"}


@dataclass(frozen=True)
class Settings:
    app_name: str
    host: str
    port: int
    log_level: str
    chat_model: str
    stt_model: str
    tts_model: str
    tts_voice: str
    dashscope_api_key: str | None
    dashscope_asr_model: str
    dashscope_llm_model: str
    dashscope_tts_model: str
    dashscope_tts_voice: str
    dashscope_tts_format: str
    dashscope_tts_stream_model: str
    dashscope_tts_stream_rate: int
    temp_dir: Path
    tour_text_dir: Path
    max_upload_mb: int
    cors_origins: list[str]
    public_base_url: str | None
    mock_openai: bool
    session_max_turns: int


def get_settings() -> Settings:
    backend_root = Path(__file__).resolve().parents[1]
    _load_dotenv(backend_root / ".env")

    temp_dir_raw = os.getenv("TEMP_DIR")
    temp_dir = Path(temp_dir_raw) if temp_dir_raw else backend_root / "app" / "temp"
    if not temp_dir.is_absolute():
        temp_dir = backend_root / temp_dir

    tour_text_dir_raw = os.getenv("TOUR_TEXT_DIR")
    tour_text_dir = Path(tour_text_dir_raw) if tour_text_dir_raw else backend_root / "app" / "tour_texts"
    if not tour_text_dir.is_absolute():
        tour_text_dir = backend_root / tour_text_dir

    cors_raw = os.getenv("CORS_ORIGINS", "*")
    cors_origins = [item.strip() for item in cors_raw.split(",") if item.strip()]

    return Settings(
        app_name=os.getenv("APP_NAME", "Digital Twin Voice Backend"),
        host=os.getenv("HOST", "0.0.0.0"),
        port=int(os.getenv("PORT", "8000")),
        log_level=os.getenv("LOG_LEVEL", "INFO").upper(),
        chat_model=os.getenv("CHAT_MODEL", "gpt-4o-mini"),
        stt_model=os.getenv("STT_MODEL", "whisper-1"),
        tts_model=os.getenv("TTS_MODEL", "gpt-4o-mini-tts"),
        tts_voice=os.getenv("TTS_VOICE", "alloy"),
        dashscope_api_key=os.getenv("DASHSCOPE_API_KEY") or None,
        dashscope_asr_model=os.getenv("DASHSCOPE_ASR_MODEL", "paraformer-realtime-v2"),
        dashscope_llm_model=os.getenv("DASHSCOPE_LLM_MODEL", "qwen-turbo"),
        dashscope_tts_model=os.getenv("DASHSCOPE_TTS_MODEL", "cosyvoice-v1"),
        dashscope_tts_voice=os.getenv("DASHSCOPE_TTS_VOICE", "loongstella"),
        dashscope_tts_format=os.getenv("DASHSCOPE_TTS_FORMAT", "mp3"),
        dashscope_tts_stream_model=os.getenv("DASHSCOPE_TTS_STREAM_MODEL", "qwen3-tts-flash"),
        dashscope_tts_stream_rate=int(os.getenv("DASHSCOPE_TTS_STREAM_RATE", "24000")),
        temp_dir=temp_dir,
        tour_text_dir=tour_text_dir,
        max_upload_mb=int(os.getenv("MAX_UPLOAD_MB", "25")),
        cors_origins=cors_origins,
        public_base_url=os.getenv("PUBLIC_BASE_URL") or None,
        mock_openai=_bool_env("MOCK_OPENAI", False),
        session_max_turns=int(os.getenv("SESSION_MAX_TURNS", "4")),
    )


settings = get_settings()
