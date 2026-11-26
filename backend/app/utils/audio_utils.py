from __future__ import annotations

import struct
import wave
from pathlib import Path


def write_wav_from_pcm16(path: Path, samples: bytes, channels: int, sample_rate: int) -> None:
    with wave.open(str(path), "wb") as wav:
        wav.setnchannels(channels)
        wav.setsampwidth(2)
        wav.setframerate(sample_rate)
        wav.writeframes(samples)


def float_to_pcm16(value: float) -> bytes:
    clamped = max(-1.0, min(1.0, value))
    integer = int(clamped * 32767.0)
    return struct.pack("<h", integer)
