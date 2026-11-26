from __future__ import annotations

import argparse
import json
import os
import sys
import time
from dataclasses import dataclass
from typing import Iterable

import requests

try:
    import psycopg2
except ImportError as exc:  # pragma: no cover
    raise SystemExit(
        "Missing dependency: psycopg2. Install with: pip install psycopg2-binary"
    ) from exc


EMBEDDING_URL = "https://dashscope.aliyuncs.com/api/v1/services/embeddings/text-embedding/text-embedding"
DEFAULT_MODEL = "text-embedding-v3"
EXPECTED_DIM = 1024

# User-provided default PostgreSQL config. Environment variables can override.
PG_CONFIG = {
    "host": "localhost",
    "port": 5433,
    "user": "postgres",
    "password": "postgres",
    "database": "postgres",
}


@dataclass
class Row:
    row_id: int
    content: str


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Backfill pengshi_rag.embedding from content using DashScope embedding API."
    )
    parser.add_argument("--table", default="pengshi_rag", help="Target table name.")
    parser.add_argument("--batch-size", type=int, default=20, help="Rows per batch.")
    parser.add_argument(
        "--api-batch-size",
        type=int,
        default=10,
        help="Texts per embedding API call.",
    )
    parser.add_argument("--model", default=DEFAULT_MODEL, help="Embedding model name.")
    parser.add_argument(
        "--expected-dim",
        type=int,
        default=EXPECTED_DIM,
        help="Expected embedding vector dimension.",
    )
    parser.add_argument(
        "--force",
        action="store_true",
        help="Re-embed all rows, including rows that already have embedding.",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Only read and embed, do not write DB.",
    )
    parser.add_argument(
        "--sleep-ms",
        type=int,
        default=0,
        help="Sleep between API calls to reduce rate pressure.",
    )
    parser.add_argument(
        "--max-retries",
        type=int,
        default=3,
        help="Max retries per API call.",
    )
    return parser.parse_args()


def get_pg_config() -> dict[str, object]:
    return {
        "host": os.getenv("PG_HOST", PG_CONFIG["host"]),
        "port": int(os.getenv("PG_PORT", str(PG_CONFIG["port"]))),
        "user": os.getenv("PG_USER", PG_CONFIG["user"]),
        "password": os.getenv("PG_PASSWORD", PG_CONFIG["password"]),
        "dbname": os.getenv("PG_DATABASE", PG_CONFIG["database"]),
    }


def get_api_key() -> str:
    api_key = os.getenv("DASHSCOPE_API_KEY", "").strip()
    if not api_key:
        raise RuntimeError("DASHSCOPE_API_KEY is empty.")
    return api_key


def fetch_rows(
    conn: psycopg2.extensions.connection,
    table: str,
    last_id: int,
    batch_size: int,
    force: bool,
) -> list[Row]:
    where_clause = "id > %s AND content IS NOT NULL AND btrim(content) <> ''"
    params: list[object] = [last_id]
    if not force:
        where_clause += " AND embedding IS NULL"
    sql = (
        f"SELECT id, content FROM {table} "
        f"WHERE {where_clause} "
        f"ORDER BY id ASC LIMIT %s"
    )
    params.append(batch_size)
    with conn.cursor() as cur:
        cur.execute(sql, params)
        rows = cur.fetchall()
    return [Row(row_id=row[0], content=row[1]) for row in rows]


def chunks(items: list[Row], size: int) -> Iterable[list[Row]]:
    for i in range(0, len(items), size):
        yield items[i : i + size]


def call_embedding_api(
    api_key: str,
    model: str,
    texts: list[str],
    expected_dim: int,
    max_retries: int,
) -> list[list[float]]:
    payload = {"model": model, "input": {"texts": texts}}
    headers = {"Authorization": f"Bearer {api_key}", "Content-Type": "application/json"}

    attempt = 0
    while True:
        attempt += 1
        try:
            resp = requests.post(EMBEDDING_URL, headers=headers, json=payload, timeout=60)
            if resp.status_code >= 500:
                raise RuntimeError(f"HTTP {resp.status_code}: {resp.text[:500]}")
            resp.raise_for_status()
            data = resp.json()
            emb_items = data.get("output", {}).get("embeddings", [])
            vectors = [item["embedding"] for item in emb_items]
            if len(vectors) != len(texts):
                raise RuntimeError(
                    f"Embedding count mismatch: got={len(vectors)} expected={len(texts)}"
                )
            for idx, vec in enumerate(vectors):
                if len(vec) != expected_dim:
                    raise RuntimeError(
                        f"Embedding dim mismatch at index {idx}: got={len(vec)} expected={expected_dim}"
                    )
            return vectors
        except Exception:
            if attempt >= max_retries:
                raise
            sleep_s = min(2 ** (attempt - 1), 8)
            time.sleep(sleep_s)


def vector_literal(vec: list[float]) -> str:
    # pgvector text format: [1,2,3]
    return "[" + ",".join(f"{v:.8f}" for v in vec) + "]"


def write_embeddings(
    conn: psycopg2.extensions.connection,
    table: str,
    row_ids: list[int],
    vectors: list[list[float]],
) -> None:
    sql = f"UPDATE {table} SET embedding = %s::vector WHERE id = %s"
    params = [(vector_literal(vec), row_id) for row_id, vec in zip(row_ids, vectors)]
    with conn.cursor() as cur:
        cur.executemany(sql, params)
    conn.commit()


def main() -> int:
    args = parse_args()
    api_key = get_api_key()
    pg_config = get_pg_config()

    print(f"[start] table={args.table} model={args.model} expected_dim={args.expected_dim}")
    print(f"[db] host={pg_config['host']} port={pg_config['port']} database={pg_config['dbname']}")

    processed = 0
    updated = 0
    last_id = 0
    start_ts = time.time()

    conn = psycopg2.connect(**pg_config)
    conn.autocommit = False
    try:
        while True:
            rows = fetch_rows(conn, args.table, last_id, args.batch_size, args.force)
            if not rows:
                break

            for group in chunks(rows, args.api_batch_size):
                texts = [r.content for r in group]
                row_ids = [r.row_id for r in group]

                vectors = call_embedding_api(
                    api_key=api_key,
                    model=args.model,
                    texts=texts,
                    expected_dim=args.expected_dim,
                    max_retries=args.max_retries,
                )

                if not args.dry_run:
                    write_embeddings(conn, args.table, row_ids, vectors)
                    updated += len(row_ids)

                processed += len(row_ids)
                last_id = row_ids[-1]
                print(
                    json.dumps(
                        {
                            "processed": processed,
                            "updated": updated,
                            "last_id": last_id,
                            "dry_run": args.dry_run,
                        },
                        ensure_ascii=False,
                    )
                )
                if args.sleep_ms > 0:
                    time.sleep(args.sleep_ms / 1000)

        elapsed = int(time.time() - start_ts)
        print(f"[done] processed={processed} updated={updated} elapsed_s={elapsed}")
        return 0
    finally:
        conn.close()


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        print(f"[error] {exc}", file=sys.stderr)
        raise
