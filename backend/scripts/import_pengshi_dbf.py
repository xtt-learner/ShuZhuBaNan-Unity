from __future__ import annotations

import argparse
import os
import struct
from dataclasses import dataclass
from pathlib import Path
from typing import Iterator

import psycopg2


DEFAULT_DBF = Path(__file__).resolve().parents[1] / "pengshi_rag.dbf"
DEFAULT_DBT = Path(__file__).resolve().parents[1] / "pengshi_rag.dbt"
MEMO_BLOCK_SIZE = 512


@dataclass
class DbfField:
    name: str
    field_type: str
    length: int


@dataclass
class RagRow:
    row_id: int
    position: str
    row_type: str
    title: str
    content: str


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Import pengshi_rag.dbf/.dbt into PostgreSQL.")
    parser.add_argument("--dbf", type=Path, default=DEFAULT_DBF)
    parser.add_argument("--dbt", type=Path, default=DEFAULT_DBT)
    parser.add_argument("--table", default="pengshi_rag")
    parser.add_argument("--truncate", action="store_true", help="Clear target table before importing.")
    return parser.parse_args()


def decode_text(raw: bytes) -> str:
    value = raw.rstrip(b" \x00")
    if not value:
        return ""

    for encoding in ("utf-8", "gb18030", "cp936"):
        try:
            return value.decode(encoding).strip()
        except UnicodeDecodeError:
            continue
    return value.decode("latin1", errors="ignore").strip()


def load_memo_map(path: Path) -> dict[int, str]:
    data = path.read_bytes()
    memo_map: dict[int, str] = {}
    total_blocks = len(data) // MEMO_BLOCK_SIZE
    for block_no in range(1, total_blocks):
        start = block_no * MEMO_BLOCK_SIZE
        block = data[start : start + MEMO_BLOCK_SIZE]
        text_bytes = block.split(b"\x1a\x1a", 1)[0].rstrip(b"\x00")
        if not text_bytes:
            continue
        memo_map[block_no] = decode_text(text_bytes)
    return memo_map


def parse_dbf_records(dbf_path: Path, memo_map: dict[int, str]) -> Iterator[RagRow]:
    with dbf_path.open("rb") as f:
        header = f.read(32)
        num_records = struct.unpack("<I", header[4:8])[0]
        header_len = struct.unpack("<H", header[8:10])[0]
        record_len = struct.unpack("<H", header[10:12])[0]

        fields: list[DbfField] = []
        f.seek(32)
        while True:
            descriptor = f.read(32)
            if not descriptor or descriptor[0] == 0x0D:
                break
            name = descriptor[:11].split(b"\x00", 1)[0].decode("ascii", errors="ignore")
            field_type = chr(descriptor[11])
            length = descriptor[16]
            fields.append(DbfField(name=name, field_type=field_type, length=length))

        f.seek(header_len)
        for _ in range(num_records):
            record = f.read(record_len)
            if not record or record[:1] == b"*":
                continue

            offset = 1
            values: dict[str, object] = {}
            for field in fields:
                raw = record[offset : offset + field.length]
                offset += field.length

                if field.field_type == "I":
                    values[field.name] = struct.unpack("<I", raw)[0]
                elif field.field_type == "M":
                    pointer_text = decode_text(raw)
                    pointer = int(pointer_text) if pointer_text.isdigit() else 0
                    values[field.name] = memo_map.get(pointer, "")
                else:
                    values[field.name] = decode_text(raw)

            yield RagRow(
                row_id=int(values["id"]),
                position=str(values.get("position", "")),
                row_type=str(values.get("type", "")),
                title=str(values.get("title", "")),
                content=str(values.get("content", "")),
            )


def get_pg_config() -> dict[str, object]:
    return {
        "host": os.getenv("PG_HOST", "localhost"),
        "port": int(os.getenv("PG_PORT", "5433")),
        "user": os.getenv("PG_USER", "postgres"),
        "password": os.getenv("PG_PASSWORD", "postgres"),
        "dbname": os.getenv("PG_DATABASE", "postgres"),
    }


def ensure_table(conn: psycopg2.extensions.connection, table: str) -> None:
    with conn.cursor() as cur:
        cur.execute("CREATE EXTENSION IF NOT EXISTS vector")
        cur.execute(
            f"""
            CREATE TABLE IF NOT EXISTS {table} (
                id INTEGER PRIMARY KEY,
                position TEXT NOT NULL,
                type TEXT NOT NULL,
                title TEXT NOT NULL,
                content TEXT NOT NULL,
                embedding vector(1024)
            )
            """
        )
    conn.commit()


def import_rows(conn: psycopg2.extensions.connection, table: str, rows: list[RagRow], truncate: bool) -> int:
    with conn.cursor() as cur:
        if truncate:
            cur.execute(f"TRUNCATE TABLE {table}")

        cur.executemany(
            f"""
            INSERT INTO {table} (id, position, type, title, content, embedding)
            VALUES (%s, %s, %s, %s, %s, NULL)
            ON CONFLICT (id) DO UPDATE SET
                position = EXCLUDED.position,
                type = EXCLUDED.type,
                title = EXCLUDED.title,
                content = EXCLUDED.content,
                embedding = NULL
            """,
            [(row.row_id, row.position, row.row_type, row.title, row.content) for row in rows],
        )
    conn.commit()
    return len(rows)


def main() -> int:
    args = parse_args()
    if not args.dbf.exists():
        raise FileNotFoundError(f"DBF file not found: {args.dbf}")
    if not args.dbt.exists():
        raise FileNotFoundError(f"DBT file not found: {args.dbt}")

    memo_map = load_memo_map(args.dbt)
    rows = list(parse_dbf_records(args.dbf, memo_map))
    if not rows:
        raise RuntimeError("No rows parsed from DBF.")

    print(f"[parsed] rows={len(rows)} first_id={rows[0].row_id} last_id={rows[-1].row_id}")

    conn = psycopg2.connect(**get_pg_config())
    try:
        ensure_table(conn, args.table)
        count = import_rows(conn, args.table, rows, truncate=args.truncate)
        with conn.cursor() as cur:
            cur.execute(f"SELECT COUNT(*) FROM {args.table}")
            total = cur.fetchone()[0]
        conn.commit()
        print(f"[imported] inserted_or_updated={count} total={total} table={args.table}")
        return 0
    finally:
        conn.close()


if __name__ == "__main__":
    raise SystemExit(main())
