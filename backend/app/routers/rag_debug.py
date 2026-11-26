from __future__ import annotations

from fastapi import APIRouter
from pydantic import BaseModel, Field
from starlette.concurrency import run_in_threadpool

from app.services.rag_service import rag_service

router = APIRouter(tags=["rag-debug"])


class RagRetrieveTestRequest(BaseModel):
    query: str = Field(min_length=1)
    top_k: int = Field(default=5, ge=1, le=20)
    position: str | None = None
    type: str | None = None
    model: str = Field(default="text-embedding-v3")


class RagHit(BaseModel):
    id: int
    title: str
    position: str
    type: str
    score: float
    snippet: str


class RagRetrieveTestResponse(BaseModel):
    success: bool = True
    model: str
    top_k: int
    hits: list[RagHit]


@router.post("/rag/retrieve-test", response_model=RagRetrieveTestResponse)
async def rag_retrieve_test(request: RagRetrieveTestRequest) -> RagRetrieveTestResponse:
    scene_context = {}
    if request.position:
        scene_context["position"] = request.position
    if request.type:
        scene_context["type"] = request.type

    results = await run_in_threadpool(rag_service.retrieve, request.query, scene_context, request.top_k)
    hits = [
        RagHit(
            id=item.id,
            title=item.title,
            position=item.position,
            type=item.type,
            score=item.score,
            snippet=item.snippet,
        )
        for item in results
    ]
    return RagRetrieveTestResponse(model=request.model, top_k=request.top_k, hits=hits)
