from __future__ import annotations

from fastapi import APIRouter
from fastapi.responses import HTMLResponse
from pydantic import BaseModel, Field

from app.services.text_clean_service import text_clean_service

router = APIRouter(tags=["local-debug"])


class TextCleanTestRequest(BaseModel):
    text: str = Field(min_length=1)


class TextCleanTestResponse(BaseModel):
    success: bool = True
    raw_text: str
    normalized_text: str


@router.post("/api/text-clean-test", response_model=TextCleanTestResponse)
async def text_clean_test(request: TextCleanTestRequest) -> TextCleanTestResponse:
    normalized = text_clean_service.normalize(request.text)
    return TextCleanTestResponse(raw_text=request.text, normalized_text=normalized)


@router.get("/debug/local-chat", response_class=HTMLResponse)
async def local_chat_debug_page() -> HTMLResponse:
    html = """<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>Digital Twin Local Chat Debug</title>
  <style>
    body { font-family: Arial, sans-serif; margin: 24px; background: #f7f8fa; color: #222; }
    .panel { background: #fff; border-radius: 10px; padding: 16px; box-shadow: 0 2px 10px rgba(0,0,0,.06); max-width: 960px; }
    .row { display: flex; gap: 12px; margin-bottom: 12px; flex-wrap: wrap; }
    .col { flex: 1; min-width: 280px; }
    label { display: block; margin-bottom: 6px; font-weight: 600; }
    input, textarea, button { width: 100%; box-sizing: border-box; padding: 10px; border: 1px solid #d0d7de; border-radius: 8px; }
    textarea { min-height: 88px; resize: vertical; font-family: Consolas, monospace; }
    button { background: #1677ff; color: #fff; border: 0; cursor: pointer; font-weight: 600; }
    button:disabled { opacity: .6; cursor: not-allowed; }
    #log { background: #0f172a; color: #e2e8f0; padding: 12px; border-radius: 8px; min-height: 240px; white-space: pre-wrap; }
    .tip { color: #555; font-size: 13px; margin-top: 8px; }
  </style>
</head>
<body>
  <div class="panel">
    <h2>本地文本对话调试页</h2>
    <p>用于在本机快速测试 <code>/api/chat</code>，自动复用同一个 <code>session_id</code>。</p>
    <div class="row">
      <div class="col">
        <label for="baseUrl">Base URL</label>
        <input id="baseUrl" value="" />
      </div>
      <div class="col">
        <label for="sessionId">Session ID</label>
        <input id="sessionId" value="" />
      </div>
    </div>
    <div class="row">
      <div class="col">
        <label for="sceneContext">scene_context JSON（可选）</label>
        <textarea id="sceneContext">{}</textarea>
      </div>
    </div>
    <div class="row">
      <div class="col">
        <label for="userText">用户问题</label>
        <textarea id="userText" placeholder="例如：我刚才叫什么？"></textarea>
      </div>
    </div>
    <div class="row">
      <div class="col">
        <button id="sendBtn">发送到 /api/chat</button>
      </div>
    </div>
    <div id="log"></div>
    <p class="tip">提示：若你在 Redis 模式，可在 redis-cli 中查看 <code>session:{session_id}:turns</code>。</p>
  </div>

  <script>
    const baseUrlEl = document.getElementById("baseUrl");
    const sessionIdEl = document.getElementById("sessionId");
    const sceneContextEl = document.getElementById("sceneContext");
    const userTextEl = document.getElementById("userText");
    const sendBtn = document.getElementById("sendBtn");
    const logEl = document.getElementById("log");

    const savedSession = localStorage.getItem("dt_debug_session_id");
    const savedBaseUrl = localStorage.getItem("dt_debug_base_url");
    baseUrlEl.value = savedBaseUrl || window.location.origin;
    sessionIdEl.value = savedSession || ("debug-" + Math.random().toString(16).slice(2, 10));

    function appendLog(text) {
      const ts = new Date().toLocaleTimeString();
      logEl.textContent += `[${ts}] ${text}\\n`;
      logEl.scrollTop = logEl.scrollHeight;
    }

    async function sendChat() {
      const userText = userTextEl.value.trim();
      if (!userText) {
        appendLog("请输入用户问题。");
        return;
      }

      let sceneContext = {};
      try {
        sceneContext = JSON.parse(sceneContextEl.value || "{}");
      } catch (e) {
        appendLog("scene_context 不是合法 JSON。");
        return;
      }

      const baseUrl = baseUrlEl.value.trim().replace(/\\/$/, "");
      const sessionId = sessionIdEl.value.trim();
      if (!baseUrl || !sessionId) {
        appendLog("Base URL 和 Session ID 不能为空。");
        return;
      }

      localStorage.setItem("dt_debug_session_id", sessionId);
      localStorage.setItem("dt_debug_base_url", baseUrl);
      sendBtn.disabled = true;
      appendLog("USER: " + userText);

      try {
        const resp = await fetch(baseUrl + "/api/chat", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            session_id: sessionId,
            user_text: userText,
            scene_context: sceneContext,
            client_meta: { entrypoint: "local-debug-page" }
          })
        });
        const data = await resp.json();
        if (!resp.ok) {
          appendLog("ERROR: " + JSON.stringify(data));
          return;
        }
        appendLog("AI: " + (data.answer_text || "(empty)"));
      } catch (err) {
        appendLog("REQUEST FAILED: " + String(err));
      } finally {
        sendBtn.disabled = false;
      }
    }

    sendBtn.addEventListener("click", sendChat);
  </script>
</body>
</html>
"""
    return HTMLResponse(content=html)


@router.get("/debug/local-voice", response_class=HTMLResponse)
async def local_voice_debug_page() -> HTMLResponse:
    html = """<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <title>Digital Twin Local Voice Debug</title>
  <style>
    body { font-family: Arial, sans-serif; margin: 24px; background: #f7f8fa; color: #222; }
    .panel { background: #fff; border-radius: 10px; padding: 16px; box-shadow: 0 2px 10px rgba(0,0,0,.06); max-width: 960px; }
    .row { display: flex; gap: 12px; margin-bottom: 12px; flex-wrap: wrap; }
    .col { flex: 1; min-width: 280px; }
    label { display: block; margin-bottom: 6px; font-weight: 600; }
    input, textarea, button, select { width: 100%; box-sizing: border-box; padding: 10px; border: 1px solid #d0d7de; border-radius: 8px; }
    textarea { min-height: 88px; resize: vertical; font-family: Consolas, monospace; }
    button { background: #1677ff; color: #fff; border: 0; cursor: pointer; font-weight: 600; }
    button.secondary { background: #475569; }
    button:disabled { opacity: .6; cursor: not-allowed; }
    #log { background: #0f172a; color: #e2e8f0; padding: 12px; border-radius: 8px; min-height: 260px; white-space: pre-wrap; }
    .tip { color: #555; font-size: 13px; margin-top: 8px; }
    .status { font-size: 13px; color: #334155; margin: 6px 0; }
    audio { width: 100%; margin-top: 8px; }
  </style>
</head>
<body>
  <div class="panel">
    <h2>本地语音/文本调试页</h2>
    <p>支持两条并行调试链路：浏览器录音调用 <code>/api/ask-by-audio</code>；或文本直接调用 <code>/api/chat</code>（可用于RAG验收）。</p>

    <div class="row">
      <div class="col">
        <label for="baseUrl">Base URL</label>
        <input id="baseUrl" value="" />
      </div>
      <div class="col">
        <label for="sessionId">Session ID</label>
        <input id="sessionId" value="" />
      </div>
    </div>

    <div class="row">
      <div class="col">
        <label for="sceneContext">scene_context JSON（可选）</label>
        <textarea id="sceneContext">{}</textarea>
      </div>
      <div class="col">
        <label for="enableTts">enable_tts</label>
        <select id="enableTts">
          <option value="true" selected>true</option>
          <option value="false">false</option>
        </select>
      </div>
    </div>

    <div class="row">
      <div class="col">
        <button id="startBtn">开始录音</button>
      </div>
      <div class="col">
        <button id="stopBtn" class="secondary" disabled>停止并发送</button>
      </div>
    </div>

    <div class="row">
      <div class="col">
        <label for="userText">文本提问（可直接测 RAG）</label>
        <textarea id="userText" placeholder="例如：请介绍一下这个展品的历史背景"></textarea>
      </div>
    </div>
    <div class="row">
      <div class="col">
        <button id="cleanTextBtn" class="secondary">测试文本清理</button>
      </div>
      <div class="col">
        <label for="normalizedPreview">清理结果预览</label>
        <textarea id="normalizedPreview" readonly placeholder="点击“测试文本清理”后显示"></textarea>
      </div>
    </div>

    <div class="row">
      <div class="col">
        <button id="speechToTextBtn" class="secondary">浏览器语音识别填入文本</button>
      </div>
      <div class="col">
        <button id="sendTextBtn">发送到 /api/chat</button>
      </div>
    </div>

    <div class="status" id="status">状态：待命</div>
    <audio id="player" controls></audio>
    <div id="log"></div>
    <p class="tip">提示：浏览器录音一般是 webm；若后端 STT 仅支持 wav，可先用“文本提问”链路继续验证 RAG。</p>
  </div>

  <script>
    const baseUrlEl = document.getElementById("baseUrl");
    const sessionIdEl = document.getElementById("sessionId");
    const sceneContextEl = document.getElementById("sceneContext");
    const enableTtsEl = document.getElementById("enableTts");
    const startBtn = document.getElementById("startBtn");
    const stopBtn = document.getElementById("stopBtn");
    const userTextEl = document.getElementById("userText");
    const cleanTextBtn = document.getElementById("cleanTextBtn");
    const normalizedPreviewEl = document.getElementById("normalizedPreview");
    const speechToTextBtn = document.getElementById("speechToTextBtn");
    const sendTextBtn = document.getElementById("sendTextBtn");
    const statusEl = document.getElementById("status");
    const logEl = document.getElementById("log");
    const playerEl = document.getElementById("player");

    let mediaRecorder = null;
    let chunks = [];
    let stream = null;

    const savedSession = localStorage.getItem("dt_debug_session_id");
    const savedBaseUrl = localStorage.getItem("dt_debug_base_url");
    baseUrlEl.value = savedBaseUrl || window.location.origin;
    sessionIdEl.value = savedSession || ("voice-debug-" + Math.random().toString(16).slice(2, 10));

    function setStatus(text) {
      statusEl.textContent = "状态：" + text;
    }

    function appendLog(text) {
      const ts = new Date().toLocaleTimeString();
      logEl.textContent += `[${ts}] ${text}\\n`;
      logEl.scrollTop = logEl.scrollHeight;
    }

    function parseSceneContext() {
      try {
        return JSON.parse(sceneContextEl.value || "{}");
      } catch {
        return null;
      }
    }

    function commonInputs() {
      const baseUrl = baseUrlEl.value.trim().replace(/\\/$/, "");
      const sessionId = sessionIdEl.value.trim();
      const scene = parseSceneContext();
      if (!baseUrl || !sessionId) {
        appendLog("Base URL 和 Session ID 不能为空。");
        return null;
      }
      if (scene === null) {
        appendLog("scene_context 不是合法 JSON。");
        return null;
      }
      localStorage.setItem("dt_debug_session_id", sessionId);
      localStorage.setItem("dt_debug_base_url", baseUrl);
      return { baseUrl, sessionId, scene };
    }

    async function startRecord() {
      const scene = parseSceneContext();
      if (scene === null) {
        appendLog("scene_context 不是合法 JSON。");
        return;
      }
      try {
        stream = await navigator.mediaDevices.getUserMedia({ audio: true });
        chunks = [];
        mediaRecorder = new MediaRecorder(stream);
        mediaRecorder.ondataavailable = (event) => {
          if (event.data && event.data.size > 0) {
            chunks.push(event.data);
          }
        };
        mediaRecorder.onstop = sendAudio;
        mediaRecorder.start();
        startBtn.disabled = true;
        stopBtn.disabled = false;
        setStatus("录音中...");
        appendLog("开始录音。");
      } catch (err) {
        appendLog("无法开启麦克风：" + String(err));
        setStatus("麦克风不可用");
      }
    }

    async function stopRecord() {
      if (!mediaRecorder || mediaRecorder.state === "inactive") return;
      mediaRecorder.stop();
      startBtn.disabled = true;
      stopBtn.disabled = true;
      setStatus("录音结束，准备上传...");
      if (stream) {
        stream.getTracks().forEach(track => track.stop());
      }
    }

    async function sendAudio() {
      const audioBlob = new Blob(chunks, { type: mediaRecorder.mimeType || "audio/webm" });
      if (audioBlob.size <= 0) {
        appendLog("录音为空，请重试。");
        startBtn.disabled = false;
        stopBtn.disabled = true;
        setStatus("待命");
        return;
      }

      const common = commonInputs();
      if (!common) {
        startBtn.disabled = false;
        stopBtn.disabled = true;
        setStatus("待命");
        return;
      }
      const { baseUrl, sessionId, scene } = common;

      const formData = new FormData();
      formData.append("session_id", sessionId);
      formData.append("enable_tts", enableTtsEl.value);
      formData.append("scene_context", JSON.stringify(scene));
      formData.append("audio", audioBlob, "debug_audio.webm");

      setStatus("上传中...");
      appendLog(`上传语音 (${Math.round(audioBlob.size / 1024)} KB) 到 /api/ask-by-audio`);
      try {
        const resp = await fetch(baseUrl + "/api/ask-by-audio", {
          method: "POST",
          body: formData,
        });
        const data = await resp.json();
        if (!resp.ok) {
          appendLog("ERROR: " + JSON.stringify(data));
          if ((data?.error?.code || "") === "unsupported_audio_format") {
            appendLog("提示：后端当前 STT 仅支持 WAV。你可以改用下方“发送到 /api/chat”先完成 RAG 文本测试。");
          }
          setStatus("请求失败");
          return;
        }
        appendLog("STT: " + (data.user_text || "(empty)"));
        appendLog("AI : " + (data.answer_text || "(empty)"));
        appendLog("session_id: " + (data.session_id || "(none)"));

        if (data.audio_url) {
          const audioUrl = data.audio_url.startsWith("http")
            ? data.audio_url
            : (baseUrl + data.audio_url);
          playerEl.src = audioUrl;
          try {
            await playerEl.play();
            appendLog("开始播放 TTS。");
          } catch (playErr) {
            appendLog("自动播放失败，请手动点击播放器播放。");
          }
        } else {
          appendLog("未返回 audio_url（可能 enable_tts=false）。");
        }
        setStatus("完成");
      } catch (err) {
        appendLog("REQUEST FAILED: " + String(err));
        setStatus("请求失败");
      } finally {
        startBtn.disabled = false;
        stopBtn.disabled = true;
      }
    }

    async function sendTextChat() {
      const common = commonInputs();
      if (!common) return;
      const { baseUrl, sessionId, scene } = common;
      const userText = userTextEl.value.trim();
      if (!userText) {
        appendLog("请输入文本问题。");
        return;
      }
      sendTextBtn.disabled = true;
      appendLog("TEXT USER: " + userText);
      try {
        const resp = await fetch(baseUrl + "/api/chat", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            session_id: sessionId,
            user_text: userText,
            scene_context: scene,
            client_meta: { entrypoint: "local-voice-debug-text" }
          })
        });
        const data = await resp.json();
        if (!resp.ok) {
          appendLog("ERROR: " + JSON.stringify(data));
          return;
        }
        appendLog("TEXT AI : " + (data.answer_text || "(empty)"));
      } catch (err) {
        appendLog("REQUEST FAILED: " + String(err));
      } finally {
        sendTextBtn.disabled = false;
      }
    }

    async function runTextCleanTest() {
      const common = commonInputs();
      if (!common) return;
      const { baseUrl } = common;
      const rawText = userTextEl.value.trim();
      if (!rawText) {
        appendLog("请先输入文本再测试清理。");
        return;
      }
      cleanTextBtn.disabled = true;
      try {
        const resp = await fetch(baseUrl + "/api/text-clean-test", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ text: rawText }),
        });
        const data = await resp.json();
        if (!resp.ok) {
          appendLog("文本清理测试失败: " + JSON.stringify(data));
          return;
        }
        normalizedPreviewEl.value = data.normalized_text || "";
        appendLog("文本清理测试完成。");
      } catch (err) {
        appendLog("文本清理测试请求失败: " + String(err));
      } finally {
        cleanTextBtn.disabled = false;
      }
    }

    async function speechToTextBrowser() {
      const SpeechRecognition = window.SpeechRecognition || window.webkitSpeechRecognition;
      if (!SpeechRecognition) {
        appendLog("当前浏览器不支持 SpeechRecognition。");
        return;
      }
      speechToTextBtn.disabled = true;
      const rec = new SpeechRecognition();
      rec.lang = "zh-CN";
      rec.interimResults = false;
      rec.maxAlternatives = 1;
      setStatus("浏览器语音识别中...");
      rec.onresult = (event) => {
        const text = event.results?.[0]?.[0]?.transcript || "";
        if (text) {
          userTextEl.value = text.trim();
          appendLog("浏览器识别文本: " + userTextEl.value);
        } else {
          appendLog("浏览器识别为空。");
        }
      };
      rec.onerror = (event) => {
        appendLog("浏览器语音识别失败: " + (event.error || "unknown"));
      };
      rec.onend = () => {
        speechToTextBtn.disabled = false;
        setStatus("待命");
      };
      rec.start();
    }

    startBtn.addEventListener("click", startRecord);
    stopBtn.addEventListener("click", stopRecord);
    cleanTextBtn.addEventListener("click", runTextCleanTest);
    sendTextBtn.addEventListener("click", sendTextChat);
    speechToTextBtn.addEventListener("click", speechToTextBrowser);
  </script>
</body>
</html>
"""
    return HTMLResponse(content=html)
