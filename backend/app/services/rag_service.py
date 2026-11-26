from __future__ import annotations

import logging
import os
from dataclasses import dataclass
from typing import Any

import requests

logger = logging.getLogger("digital_twin.rag")

EMBEDDING_URL = "https://dashscope.aliyuncs.com/api/v1/services/embeddings/text-embedding/text-embedding"


@dataclass
class RagHit:
    id: int
    title: str
    position: str
    type: str
    snippet: str
    score: float


class RagService:
    def __init__(self) -> None:
        self._enabled = os.getenv("RAG_ENABLED", "true").strip().lower() in {"1", "true", "yes", "on"}
        self._model = os.getenv("RAG_EMBED_MODEL", "text-embedding-v3").strip()
        self._table = os.getenv("RAG_TABLE", "pengshi_rag").strip()
        self._top_k = int(os.getenv("RAG_TOP_K", "5"))
        self._min_score = float(os.getenv("RAG_MIN_SCORE", "0.05"))
        self._pg_host = os.getenv("PG_HOST", "localhost").strip()
        self._pg_port = int(os.getenv("PG_PORT", "5433"))
        self._pg_user = os.getenv("PG_USER", "postgres").strip()
        self._pg_password = os.getenv("PG_PASSWORD", "postgres").strip()
        self._pg_database = os.getenv("PG_DATABASE", "postgres").strip()

    def is_enabled(self) -> bool:
        return self._enabled

    def retrieve(
        self,
        query: str,
        scene_context: dict[str, Any],
        top_k: int | None = None,
    ) -> list[RagHit]:
        if not self._enabled:
            return []
        query_text = (query or "").strip()
        if not query_text:
            return []

        try:
            vector = self._embed_text(query_text)
            rows = self._query_pgvector(
                query_vector=vector,
                top_k=max(1, top_k or self._top_k),
                scene_context=scene_context or {},
            )
            hits = [
                RagHit(
                    id=row[0],
                    title=row[1] or "",
                    position=row[2] or "",
                    type=row[3] or "",
                    snippet=row[4] or "",
                    score=float(row[5]) if row[5] is not None else 0.0,
                )
                for row in rows
            ]
            filtered = [hit for hit in hits if hit.score >= self._min_score]
            logger.info(
                "rag_retrieve_done total=%s filtered=%s threshold=%.3f",
                len(hits),
                len(filtered),
                self._min_score,
            )
            return filtered
        except Exception as exc:
            logger.warning("rag_retrieve_failed fallback_to_non_rag details=%s", exc)
            return []

    def _embed_text(self, text: str) -> list[float]:
        api_key = (os.getenv("DASHSCOPE_API_KEY") or "").strip()
        if not api_key:
            raise RuntimeError("DASHSCOPE_API_KEY is empty.")
        payload = {"model": self._model, "input": {"texts": [text]}}
        headers = {"Authorization": f"Bearer {api_key}", "Content-Type": "application/json"}
        resp = requests.post(EMBEDDING_URL, headers=headers, json=payload, timeout=60)
        resp.raise_for_status()
        data = resp.json()
        embedding = data["output"]["embeddings"][0]["embedding"]
        if not isinstance(embedding, list) or not embedding:
            raise RuntimeError("Embedding API returned empty vector.")
        return embedding

    def _query_pgvector(
        self,
        query_vector: list[float],
        top_k: int,
        scene_context: dict[str, Any],
    ) -> list[tuple[Any, ...]]:
        try:
            import psycopg2
        except ImportError as exc:
            raise RuntimeError("Missing dependency psycopg2-binary.") from exc

        # Reserved filter points for future exhibit/location narrowing.
        position_filter = scene_context.get("position")
        type_filter = scene_context.get("type")

        sql = (
            f"SELECT id, title, position, type, LEFT(content, 180) AS snippet, "
            f"(1 - (embedding <=> %s::vector)) AS score "
            f"FROM {self._table} WHERE embedding IS NOT NULL "
        )
        params: list[Any] = [self._vector_literal(query_vector)]

        if position_filter:
            sql += "AND position = %s "
            params.append(str(position_filter))
        if type_filter:
            sql += "AND type = %s "
            params.append(str(type_filter))

        sql += "ORDER BY embedding <=> %s::vector LIMIT %s"
        params.extend([self._vector_literal(query_vector), top_k])

        conn = psycopg2.connect(
            host=self._pg_host,
            port=self._pg_port,
            user=self._pg_user,
            password=self._pg_password,
            dbname=self._pg_database,
        )
        conn.autocommit = True
        try:
            with conn.cursor() as cur:
                cur.execute(sql, params)
                return cur.fetchall()
        finally:
            conn.close()

    def _vector_literal(self, vec: list[float]) -> str:
        return "[" + ",".join(f"{v:.8f}" for v in vec) + "]"


rag_service = RagService()
