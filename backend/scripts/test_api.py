from __future__ import annotations

import argparse
import json
from pathlib import Path

import httpx


def print_json(title: str, response: httpx.Response) -> None:
    print(f"\n== {title} ==")
    print(f"HTTP {response.status_code}")
    try:
        print(json.dumps(response.json(), ensure_ascii=False, indent=2))
    except ValueError:
        print(response.text[:1000])


def main() -> None:
    parser = argparse.ArgumentParser(description="Smoke test the Digital Twin voice backend.")
    parser.add_argument("--base-url", default="http://127.0.0.1:8000")
    parser.add_argument("--audio", type=Path, help="Audio file for STT and ask-by-audio tests.")
    parser.add_argument("--session-id", default="local-test-session")
    args = parser.parse_args()

    base_url = args.base_url.rstrip("/")
    with httpx.Client(timeout=120) as client:
        response = client.get(f"{base_url}/health")
        print_json("health", response)

        response = client.post(
            f"{base_url}/api/chat",
            json={
                "session_id": args.session_id,
                "user_text": "请用一句话介绍这个展品。",
                "scene_context": {
                    "exhibit_id": "1",
                    "exhibit_name": "展示物品",
                    "description": "Unity 场景中的测试展品。",
                },
                "client_meta": {"source": "scripts/test_api.py"},
            },
        )
        print_json("chat", response)

        response = client.post(
            f"{base_url}/api/tts",
            json={"session_id": args.session_id, "text": "这是一次语音合成接口测试。"},
        )
        print_json("tts", response)

        if args.audio:
            with args.audio.open("rb") as audio_file:
                response = client.post(
                    f"{base_url}/api/stt",
                    data={"session_id": args.session_id},
                    files={"audio": (args.audio.name, audio_file, "audio/wav")},
                )
            print_json("stt", response)

            with args.audio.open("rb") as audio_file:
                response = client.post(
                    f"{base_url}/api/ask-by-audio",
                    data={
                        "session_id": args.session_id,
                        "enable_tts": "true",
                        "scene_context": json.dumps(
                            {"exhibit_id": "1", "exhibit_name": "展示物品"},
                            ensure_ascii=False,
                        ),
                    },
                    files={"audio": (args.audio.name, audio_file, "audio/wav")},
                )
            print_json("ask-by-audio", response)
        else:
            print("\nNo --audio provided; skipped STT and ask-by-audio.")


if __name__ == "__main__":
    main()
