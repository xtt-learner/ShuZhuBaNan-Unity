from __future__ import annotations

import logging

from fastapi import FastAPI, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse
from fastapi.staticfiles import StaticFiles

from app.config import settings
from app.routers import ask_audio, chat, client_event, health, local_debug, rag_debug, stt, tour_narration, tts
from app.services.file_service import file_service
from app.utils.errors import AppError
from app.utils.logger import configure_logging


configure_logging(settings.log_level)
file_service.ensure_directories()
tour_narration.tour_narration_service.ensure_directory()
logger = logging.getLogger("digital_twin.startup")

app = FastAPI(title=settings.app_name)

app.add_middleware(
    CORSMiddleware,
    allow_origins=settings.cors_origins,
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)


@app.exception_handler(AppError)
async def app_error_handler(_: Request, exc: AppError) -> JSONResponse:
    return JSONResponse(
        status_code=exc.status_code,
        content={
            "success": False,
            "error": {
                "code": exc.code,
                "message": exc.message,
                "details": exc.details,
            },
        },
    )


@app.exception_handler(Exception)
async def unhandled_error_handler(_: Request, exc: Exception) -> JSONResponse:
    return JSONResponse(
        status_code=500,
        content={
            "success": False,
            "error": {
                "code": "internal_error",
                "message": "Server error while handling the request.",
                "details": str(exc),
            },
        },
    )


app.mount("/temp", StaticFiles(directory=str(settings.temp_dir)), name="temp")


@app.on_event("startup")
async def startup_log() -> None:
    stt_mode = "mock" if settings.mock_openai else "real_dashscope"
    provider = "mock" if settings.mock_openai else "dashscope"
    logger.info(
        "voice_backend_ready provider=%s stt_mode=%s asr_model=%s llm_model=%s tts_model=%s tts_stream_model=%s public_base_url=%s",
        provider,
        stt_mode,
        settings.dashscope_asr_model if not settings.mock_openai else settings.stt_model,
        settings.dashscope_llm_model if not settings.mock_openai else settings.chat_model,
        settings.dashscope_tts_model if not settings.mock_openai else settings.tts_model,
        settings.dashscope_tts_stream_model if not settings.mock_openai else "",
        settings.public_base_url,
    )
    if not settings.mock_openai and not settings.dashscope_api_key:
        logger.warning("MOCK_OPENAI=false but DASHSCOPE_API_KEY is empty. Real DashScope STT/chat/TTS requests will fail.")

app.include_router(health.router)
app.include_router(stt.router, prefix="/api")
app.include_router(chat.router, prefix="/api")
app.include_router(tts.router, prefix="/api")
app.include_router(tour_narration.router, prefix="/api")
app.include_router(ask_audio.router, prefix="/api")
app.include_router(client_event.router, prefix="/api")
app.include_router(rag_debug.router, prefix="/api")
app.include_router(local_debug.router)
