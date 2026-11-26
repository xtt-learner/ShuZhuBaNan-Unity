import base64
import io
import os
import re
import threading
import urllib.request
import wave

import dashscope
from dashscope import Generation
from dashscope.audio.asr.recognition import Recognition, RecognitionCallback
from dashscope.audio.http_tts.http_speech_synthesizer import HttpSpeechSynthesizer

try:
    from dashscope.audio.qwen_tts.speech_synthesizer import SpeechSynthesizer as QwenTTSSynthesizer
except ImportError:
    QwenTTSSynthesizer = None

try:
    import pyaudio
except ImportError:
    pyaudio = None


API_KEY = os.getenv("DASHSCOPE_API_KEY", "").strip()
ASR_MODEL = os.getenv("DASHSCOPE_ASR_MODEL", "paraformer-realtime-v2").strip()
LLM_MODEL = os.getenv("DASHSCOPE_LLM_MODEL", "qwen-turbo").strip()
TTS_MODEL = os.getenv("DASHSCOPE_TTS_MODEL", "qwen-tts").strip()
TTS_VOICE = os.getenv("DASHSCOPE_TTS_VOICE", "Cherry").strip()
TTS_FORMAT = os.getenv("DASHSCOPE_TTS_FORMAT", "wav").strip()
ALLOWED_QWEN_TTS_VOICES = {"Cherry", "Serena", "Ethan", "Chelsie"}

RATE = 16000
CHANNELS = 1
CHUNK = 1024
FORMAT = pyaudio.paInt16 if pyaudio is not None else None
TTS_STREAM_MODEL = os.getenv("DASHSCOPE_TTS_STREAM_MODEL", "qwen3-tts-flash").strip()
TTS_STREAM_RATE = int(os.getenv("DASHSCOPE_TTS_STREAM_RATE", "24000").strip())
ASR_STREAM_SECONDS = int(os.getenv("DASHSCOPE_ASR_STREAM_SECONDS", "5").strip())
ASR_SILENCE_MS = int(os.getenv("DASHSCOPE_ASR_SILENCE_MS", "600").strip())
ASR_SILENCE_RMS = int(os.getenv("DASHSCOPE_ASR_SILENCE_RMS", "300").strip())
ASR_BARGE_IN_RMS = int(os.getenv("DASHSCOPE_ASR_BARGE_IN_RMS", "700").strip())
ASR_BARGE_IN_MS = int(os.getenv("DASHSCOPE_ASR_BARGE_IN_MS", "180").strip())
EXIT_KEYWORDS = {"退出", "结束对话", "停止对话", "bye", "exit", "quit"}


def _ensure_api_key() -> None:
    api_key = os.getenv("DASHSCOPE_API_KEY", API_KEY).strip()
    if not api_key:
        raise RuntimeError("未提供 DASHSCOPE_API_KEY。请在 backend/.env 中配置。")
    dashscope.api_key = api_key


def _merge_text(base: str, incoming: str) -> str:
    base = (base or "").strip()
    incoming = (incoming or "").strip()
    if not incoming:
        return base
    if not base:
        return incoming
    if incoming in base:
        return base
    if base in incoming:
        return incoming

    max_overlap = min(len(base), len(incoming))
    for n in range(max_overlap, 0, -1):
        if base.endswith(incoming[:n]):
            return base + incoming[n:]
    return base + incoming


def _pcm16_rms(frame: bytes) -> int:
    if not frame:
        return 0
    count = len(frame) // 2
    if count <= 0:
        return 0
    total = 0
    for i in range(0, count * 2, 2):
        sample = int.from_bytes(frame[i : i + 2], byteorder="little", signed=True)
        total += sample * sample
    return int((total / count) ** 0.5)


def _extract_generation_text(resp) -> str:
    output = getattr(resp, "output", None)
    if isinstance(output, dict):
        text = output.get("text")
        if text:
            return str(text).strip()

        choices = output.get("choices")
        if isinstance(choices, list) and choices:
            first = choices[0]
            if isinstance(first, dict):
                message = first.get("message", {})
                content = message.get("content") if isinstance(message, dict) else None
                if content:
                    return str(content).strip()

    text = getattr(output, "text", None)
    if text:
        return str(text).strip()
    return ""


class _OnceASRCallback(RecognitionCallback):
    def __init__(self):
        self.full_text = ""

    def on_event(self, result) -> None:
        sentence = result.get_sentence() if hasattr(result, "get_sentence") else None
        if not sentence:
            return
        if isinstance(sentence, list):
            for item in sentence:
                text = item.get("text", "").strip()
                if text:
                    self.full_text = _merge_text(self.full_text, text)
        elif isinstance(sentence, dict):
            text = sentence.get("text", "").strip()
            if text:
                self.full_text = _merge_text(self.full_text, text)

    def get_text(self) -> str:
        return self.full_text.strip()


def record_audio_seconds(seconds: int = 5) -> bytes:
    if pyaudio is None:
        raise RuntimeError("当前环境未安装 pyaudio，不能使用本机麦克风录音。Unity 链路不需要此函数。")
    p = pyaudio.PyAudio()
    stream = p.open(
        format=FORMAT,
        channels=CHANNELS,
        rate=RATE,
        input=True,
        frames_per_buffer=CHUNK,
    )
    print(f"请说话（录音 {seconds} 秒）...")
    frames = []
    total = int(RATE / CHUNK * seconds)
    for _ in range(total):
        frames.append(stream.read(CHUNK, exception_on_overflow=False))

    stream.stop_stream()
    stream.close()
    p.terminate()
    return b"".join(frames)


def audio_to_text(audio_data: bytes) -> str:
    _ensure_api_key()
    callback = _OnceASRCallback()
    recognizer = Recognition(
        model=ASR_MODEL,
        callback=callback,
        format="pcm",
        sample_rate=RATE,
        language="zh-CN",
    )
    recognizer.start()
    try:
        frame_size = CHUNK * 2
        for i in range(0, len(audio_data), frame_size):
            recognizer.send_audio_frame(audio_data[i : i + frame_size])
    finally:
        recognizer.stop()

    text = callback.get_text()
    return text or "识别失败"


def audio_to_text_streaming(seconds: int | None = None) -> str:
    if pyaudio is None:
        raise RuntimeError("当前环境未安装 pyaudio，不能使用流式麦克风识别。")
    _ensure_api_key()
    callback = _OnceASRCallback()
    recognizer = Recognition(
        model=ASR_MODEL,
        callback=callback,
        format="pcm",
        sample_rate=RATE,
        language="zh-CN",
    )

    p = pyaudio.PyAudio()
    mic = p.open(
        format=FORMAT,
        channels=CHANNELS,
        rate=RATE,
        input=True,
        frames_per_buffer=CHUNK,
    )

    recognizer.start()
    try:
        ms_per_chunk = int(CHUNK * 1000 / RATE)
        silence_chunks_limit = max(1, ASR_SILENCE_MS // ms_per_chunk)
        max_chunks = None
        if seconds and seconds > 0:
            max_chunks = int(RATE / CHUNK * seconds)
        silence_chunks = 0
        speech_started = False
        chunks = 0
        while True:
            frame = mic.read(CHUNK, exception_on_overflow=False)
            recognizer.send_audio_frame(frame)
            chunks += 1
            if max_chunks and chunks >= max_chunks:
                break
            rms = _pcm16_rms(frame)
            if rms > ASR_SILENCE_RMS:
                speech_started = True
                silence_chunks = 0
            elif speech_started:
                silence_chunks += 1
                if silence_chunks >= silence_chunks_limit:
                    break
    finally:
        try:
            recognizer.stop()
        finally:
            mic.stop_stream()
            mic.close()
            p.terminate()

    text = callback.get_text()
    return text or "识别失败"


def recognize_text_with_fallback() -> str:
    try:
        return audio_to_text_streaming(seconds=None)
    except Exception:
        audio_data = record_audio_seconds(ASR_STREAM_SECONDS)
        return audio_to_text(audio_data)


def _is_exit_command(text: str) -> bool:
    normalized = (text or "").strip().lower()
    if not normalized:
        return False
    compact = re.sub(r"\s+", "", normalized)
    compact = re.sub(r"[^\w\u4e00-\u9fff]", "", compact)
    if not compact:
        return False
    return any(keyword in compact for keyword in EXIT_KEYWORDS)


def _extract_llm_chunk_text(event) -> str:
    if event is None:
        return ""
    output = getattr(event, "output", None)
    if isinstance(output, dict):
        text = output.get("text")
        if isinstance(text, str) and text:
            return text
        choices = output.get("choices")
        if isinstance(choices, list) and choices:
            first = choices[0]
            if isinstance(first, dict):
                message = first.get("message")
                if isinstance(message, dict):
                    content = message.get("content")
                    if isinstance(content, str) and content:
                        return content
                delta = first.get("delta")
                if isinstance(delta, dict):
                    content = delta.get("content")
                    if isinstance(content, str) and content:
                        return content
    if isinstance(event, dict):
        text = event.get("text")
        if isinstance(text, str) and text:
            return text
    return ""


def _append_stream_text(assembled: str, chunk: str) -> tuple[str, str]:
    if not chunk:
        return assembled, ""
    if chunk.startswith(assembled):
        addition = chunk[len(assembled) :]
        return assembled + addition, addition
    if assembled.startswith(chunk):
        return assembled, ""
    return assembled + chunk, chunk


def _split_sentences(text: str) -> tuple[list[str], str]:
    separators = "。！？!?；;.\n"
    pieces = []
    start = 0
    for i, ch in enumerate(text):
        if ch in separators:
            sentence = text[start : i + 1].strip()
            if sentence:
                pieces.append(sentence)
            start = i + 1
    remain = text[start:]
    return pieces, remain


def _sanitize_tts_text(text: str) -> str:
    if not text:
        return ""
    s = text.replace("\r", " ").replace("\n", " ").replace("\t", " ")
    s = re.sub(r"[\x00-\x1f\x7f]", "", s)
    s = re.sub(r"\s+", " ", s).strip()
    if not s:
        return ""
    if re.fullmatch(r"[\W_]+", s, flags=re.UNICODE):
        return ""
    return s


def llm_chat_non_stream_messages(messages: list[dict[str, str]]) -> str:
    _ensure_api_key()
    resp = Generation.call(
        model=LLM_MODEL,
        messages=messages,
        temperature=0.8,
        enable_thinking=False,
    )
    if getattr(resp, "status_code", None) != 200:
        raise RuntimeError(f"LLM 请求失败: {resp}")
    return _extract_generation_text(resp) or "我暂时没有生成回复。"


def llm_chat_streaming_messages(messages: list[dict[str, str]]) -> str:
    _ensure_api_key()
    result = Generation.call(
        model=LLM_MODEL,
        messages=messages,
        temperature=0.8,
        enable_thinking=False,
        stream=True,
    )
    if getattr(result, "status_code", 200) not in (200, None):
        raise RuntimeError(f"LLM 流式请求失败: {result}")

    assembled = ""
    for event in result:
        if getattr(event, "status_code", 200) not in (200, None):
            raise RuntimeError(f"LLM 流式事件失败: {event}")
        chunk = _extract_llm_chunk_text(event)
        assembled, _ = _append_stream_text(assembled, chunk)

    answer = assembled.strip()
    if not answer:
        raise RuntimeError("LLM 流式未返回有效文本")
    return answer


def llm_chat_messages(messages: list[dict[str, str]]) -> str:
    try:
        return llm_chat_streaming_messages(messages)
    except Exception:
        return llm_chat_non_stream_messages(messages)


def llm_chat(text: str) -> str:
    return llm_chat_messages([{"role": "user", "content": text}])


def _select_voice() -> str:
    voice = TTS_VOICE
    if voice not in ALLOWED_QWEN_TTS_VOICES:
        voice = "Cherry"
    return voice


def _extract_stream_audio_bytes(event) -> bytes:
    if event is None:
        return b""

    payload = event
    if hasattr(payload, "output"):
        payload = getattr(payload, "output")

    if isinstance(payload, dict):
        audio = payload.get("audio")
        if isinstance(audio, dict):
            data = audio.get("data") or audio.get("pcm") or audio.get("chunk")
            if isinstance(data, bytes):
                return data
            if isinstance(data, str):
                try:
                    return base64.b64decode(data, validate=True)
                except Exception:
                    return b""

        for key in ("audio_data", "pcm", "data", "chunk"):
            value = payload.get(key)
            if isinstance(value, bytes):
                return value
            if isinstance(value, str):
                try:
                    return base64.b64decode(value, validate=True)
                except Exception:
                    continue
    return b""


def _wav_bytes_from_pcm16(pcm: bytes, sample_rate: int) -> bytes:
    output = io.BytesIO()
    with wave.open(output, "wb") as wav_file:
        wav_file.setnchannels(1)
        wav_file.setsampwidth(2)
        wav_file.setframerate(sample_rate)
        wav_file.writeframes(pcm)
    return output.getvalue()


def text_to_audio_streaming(text: str, interrupt_event: threading.Event | None = None) -> None:
    if QwenTTSSynthesizer is None:
        raise RuntimeError("当前 dashscope 版本不支持 qwen_tts.speech_synthesizer。")
    if pyaudio is None:
        raise RuntimeError("当前环境未安装 pyaudio，不能本机流式播放。")
    _ensure_api_key()
    voice = _select_voice()
    result = QwenTTSSynthesizer.call(
        model=TTS_STREAM_MODEL,
        text=text,
        voice=voice,
        format="pcm",
        sample_rate=TTS_STREAM_RATE,
        stream=True,
    )
    if getattr(result, "status_code", 200) not in (200, None):
        raise RuntimeError(f"流式 TTS 请求失败: {result}")

    p = pyaudio.PyAudio()
    stream = p.open(
        format=pyaudio.paInt16,
        channels=1,
        rate=TTS_STREAM_RATE,
        output=True,
    )
    received = False
    try:
        for event in result:
            if interrupt_event and interrupt_event.is_set():
                break
            if getattr(event, "status_code", 200) not in (200, None):
                raise RuntimeError(f"流式 TTS 事件失败: {event}")
            chunk = _extract_stream_audio_bytes(event)
            if not chunk:
                continue
            stream.write(chunk)
            received = True
    finally:
        stream.stop_stream()
        stream.close()
        p.terminate()

    if not received:
        raise RuntimeError("流式 TTS 未返回可播放音频")


def _extract_qwen_tts_audio_bytes(result) -> bytes:
    output = getattr(result, "output", {}) or {}
    audio_data = None
    audio_url = None
    if isinstance(output, dict):
        audio = output.get("audio")
        if isinstance(audio, dict):
            audio_data = audio.get("data")
            audio_url = audio.get("url")
        if not audio_url:
            audio_url = output.get("audio_url") or output.get("url")
    if isinstance(audio_data, str):
        try:
            return base64.b64decode(audio_data, validate=True)
        except Exception:
            pass
    if isinstance(audio_data, bytes):
        return audio_data
    if audio_url:
        with urllib.request.urlopen(audio_url, timeout=30) as resp:
            return resp.read()
    return b""


def text_to_audio_streaming_wav_bytes(text: str) -> bytes:
    if QwenTTSSynthesizer is None:
        raise RuntimeError("当前 dashscope 版本不支持 qwen_tts.speech_synthesizer。")
    _ensure_api_key()
    safe_text = _sanitize_tts_text(text)
    if not safe_text:
        raise RuntimeError("TTS 文本为空或无效。")

    result = QwenTTSSynthesizer.call(
        model=TTS_STREAM_MODEL,
        text=safe_text,
        voice=_select_voice(),
        format="pcm",
        sample_rate=TTS_STREAM_RATE,
        stream=True,
    )
    if getattr(result, "status_code", 200) not in (200, None):
        raise RuntimeError(f"流式 TTS 请求失败: {result}")

    chunks = []
    for event in result:
        if getattr(event, "status_code", 200) not in (200, None):
            raise RuntimeError(f"流式 TTS 事件失败: {event}")
        chunk = _extract_stream_audio_bytes(event)
        if chunk:
            chunks.append(chunk)

    pcm = b"".join(chunks)
    if not pcm:
        raise RuntimeError("流式 TTS 未返回可播放音频")

    return _wav_bytes_from_pcm16(pcm, TTS_STREAM_RATE)


def text_to_audio_bytes(text: str) -> bytes:
    _ensure_api_key()
    safe_text = _sanitize_tts_text(text)
    if not safe_text:
        raise RuntimeError("TTS 文本为空或无效。")

    try:
        return text_to_audio_streaming_wav_bytes(safe_text)
    except Exception:
        pass

    if QwenTTSSynthesizer is not None:
        try:
            result = QwenTTSSynthesizer.call(
                model=TTS_MODEL,
                text=safe_text,
                voice=_select_voice(),
                format=TTS_FORMAT,
                sample_rate=RATE,
                stream=False,
            )
            if getattr(result, "status_code", 200) in (200, None):
                audio = _extract_qwen_tts_audio_bytes(result)
                if audio:
                    return audio
        except Exception:
            pass

    result = HttpSpeechSynthesizer.call(
        model=TTS_MODEL,
        text=safe_text,
        voice=TTS_VOICE,
        audio_format=TTS_FORMAT,
        sample_rate=RATE,
        stream=False,
    )

    audio_data = getattr(result, "audio_data", None)
    if not audio_data and getattr(result, "audio_url", None):
        with urllib.request.urlopen(result.audio_url, timeout=30) as resp:
            audio_data = resp.read()
    if not audio_data:
        raise RuntimeError(f"TTS 返回为空: {result}")
    return audio_data


def text_to_audio_download_then_play(text: str, interrupt_event: threading.Event | None = None) -> None:
    if pyaudio is None:
        raise RuntimeError("当前环境未安装 pyaudio，不能使用本机扬声器播放。")
    audio_data = text_to_audio_bytes(text)
    wf = wave.open(io.BytesIO(audio_data), "rb")
    p = pyaudio.PyAudio()
    stream = p.open(
        format=p.get_format_from_width(wf.getsampwidth()),
        channels=wf.getnchannels(),
        rate=wf.getframerate(),
        output=True,
    )
    data = wf.readframes(CHUNK)
    while data:
        if interrupt_event and interrupt_event.is_set():
            break
        stream.write(data)
        data = wf.readframes(CHUNK)

    stream.stop_stream()
    stream.close()
    p.terminate()
    wf.close()


def text_to_audio(text: str, interrupt_event: threading.Event | None = None) -> None:
    safe_text = _sanitize_tts_text(text)
    if not safe_text:
        return
    try:
        text_to_audio_streaming(safe_text, interrupt_event=interrupt_event)
    except Exception:
        text_to_audio_download_then_play(safe_text, interrupt_event=interrupt_event)


def _start_barge_in_listener(interrupt_event: threading.Event, stop_event: threading.Event) -> threading.Thread:
    def _worker() -> None:
        if pyaudio is None:
            return
        p = pyaudio.PyAudio()
        mic = None
        try:
            mic = p.open(
                format=FORMAT,
                channels=CHANNELS,
                rate=RATE,
                input=True,
                frames_per_buffer=CHUNK,
            )
            ms_per_chunk = int(CHUNK * 1000 / RATE)
            need_chunks = max(1, ASR_BARGE_IN_MS // ms_per_chunk)
            hit_chunks = 0
            while not stop_event.is_set() and not interrupt_event.is_set():
                frame = mic.read(CHUNK, exception_on_overflow=False)
                rms = _pcm16_rms(frame)
                if rms > ASR_BARGE_IN_RMS:
                    hit_chunks += 1
                    if hit_chunks >= need_chunks:
                        interrupt_event.set()
                        break
                else:
                    hit_chunks = 0
        except Exception:
            return
        finally:
            if mic is not None:
                mic.stop_stream()
                mic.close()
            p.terminate()

    t = threading.Thread(target=_worker, daemon=True)
    t.start()
    return t


def llm_chat_stream_and_tts(text: str) -> tuple[str, bool]:
    _ensure_api_key()
    result = Generation.call(
        model=LLM_MODEL,
        messages=[{"role": "user", "content": text}],
        temperature=0.8,
        enable_thinking=False,
        stream=True,
    )
    if getattr(result, "status_code", 200) not in (200, None):
        raise RuntimeError(f"LLM 流式请求失败: {result}")

    assembled = ""
    speak_buffer = ""
    spoken_any = False
    interrupted = False
    interrupt_event = threading.Event()
    stop_event = threading.Event()
    listener = _start_barge_in_listener(interrupt_event, stop_event)
    print("AI（流式）：", end="", flush=True)
    try:
        for event in result:
            if interrupt_event.is_set():
                interrupted = True
                break
            if getattr(event, "status_code", 200) not in (200, None):
                raise RuntimeError(f"LLM 流式事件失败: {event}")
            chunk = _extract_llm_chunk_text(event)
            assembled, addition = _append_stream_text(assembled, chunk)
            if not addition:
                continue
            print(addition, end="", flush=True)
            speak_buffer += addition
            sentences, remain = _split_sentences(speak_buffer)
            for sentence in sentences:
                if interrupt_event.is_set():
                    interrupted = True
                    break
                safe_sentence = _sanitize_tts_text(sentence)
                if not safe_sentence:
                    continue
                text_to_audio(safe_sentence, interrupt_event=interrupt_event)
                spoken_any = True
            if interrupted:
                break
            speak_buffer = remain

        tail = _sanitize_tts_text(speak_buffer)
        if tail and not interrupt_event.is_set():
            text_to_audio(tail, interrupt_event=interrupt_event)
            spoken_any = True
        if interrupt_event.is_set():
            interrupted = True
    finally:
        stop_event.set()
        listener.join(timeout=1.0)
    print()
    answer = assembled.strip()
    if not answer:
        raise RuntimeError("LLM 流式未返回有效文本")
    if not spoken_any and not interrupted:
        raise RuntimeError("LLM 流式未触发可播放片段")
    return answer, interrupted


def chat_and_speak_with_fallback(text: str) -> tuple[str, bool]:
    try:
        return llm_chat_stream_and_tts(text)
    except Exception:
        answer = llm_chat(text)
        print(f"AI：{answer}")
        text_to_audio(answer)
        return answer, False


if __name__ == "__main__":
    try:
        api_key = API_KEY
        if not api_key:
            api_key = input("请输入 DASHSCOPE_API_KEY：").strip()
            os.environ["DASHSCOPE_API_KEY"] = api_key
        if not api_key:
            raise RuntimeError("未提供 API Key。请设置环境变量或启动时输入。")
        dashscope.api_key = api_key

        print("已进入多轮对话模式（可说“退出”结束，或按 Ctrl+C 退出）")
        round_idx = 1
        while True:
            try:
                print(f"\n--- 第 {round_idx} 轮 ---")
                text = recognize_text_with_fallback()
                if not text or text == "识别失败":
                    print("未识别到有效语音，请再试一次。")
                    continue
                print(f"你说：{text}")
                if _is_exit_command(text):
                    print("收到退出指令，结束对话。")
                    break
                chat_and_speak_with_fallback(text)
                round_idx += 1
            except KeyboardInterrupt:
                raise
            except Exception as e:
                print(f"本轮失败，已自动继续下一轮：{e}")
                continue
    except KeyboardInterrupt:
        print("\n已通过 Ctrl+C 退出")
    except Exception as e:
        print(f"错误：{e}")
