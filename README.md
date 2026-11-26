# 数筑巴南 · Unity Edition

**基于 Unity 的传统建筑数字孪生与智能导览平台。**

项目以在彭氏民居实地采集的场景为展示内容，使用 Unity 与 PICO 构建沉浸式建筑空间，将 Gaussian Splatting 场景、展品模型交互、语音问答和空间导航接入同一套体验。用户可以在建筑中漫游、查看展品，通过语音获取讲解，或前往指定房间与展项。

本仓库包含 Unity 版本的客户端与配套后端：`unity/` 提供 XR 组件源码，`backend/` 提供 FastAPI 语音与知识服务。两部分随同一版本维护，获取本仓库即可开始客户端与后端联调。模型、场景内容、图片、音视频和知识库由本地内容工程提供，源码包不包含这些数据。

## 核心功能

- **建筑空间浏览**：组织 Gaussian Splatting 与 Mesh 内容，配合碰撞代理、出生点和 XR 移动交互完成空间漫游。
- **展品交互**：通过控制器射线选择展品，查看文字、图片及三维模型。
- **场景语音问答**：录音时携带当前场景与展品信息，后端结合会话历史和知识库生成回答并合成语音。
- **语音导航与导览**：将“带我去前门大厅”“停止导览”等指令转为场景切换、定点导航和导览控制。
- **建筑结构讲解**：通过结构标签、高亮与讲解序列展示建筑构成。
- **多场景扩展**：共享 XR、语音和查看器系统，新增房间时复用内容模板与交互组件。

## 系统架构

```mermaid
flowchart LR
    subgraph Unity[Unity XR 客户端]
        Boot[Bootstrap 启动与场景加载]
        Systems[TemplateSystems 公共系统]
        Content[建筑与展品内容场景]
        Voice[录音 / 场景上下文 / 命令执行]
        Boot --> Systems
        Boot --> Content
        Systems <--> Content
        Systems <--> Voice
    end
    subgraph API[FastAPI 后端]
        Ask[音频问答接口]
        STT[语音识别]
        Command[指令识别]
        Chat[上下文问答]
        TTS[语音合成]
        Ask --> STT --> Command
        Command -->|知识问答| Chat
        Command -->|交互指令回复| TTS
        Chat --> TTS
    end
    Voice <-->|HTTP / JSON / WAV| Ask
    Chat <--> Session[Redis / 内存会话]
    Chat <--> RAG[PostgreSQL + pgvector]
    STT --> DashScope[DashScope 模型服务]
    Chat --> DashScope
    TTS --> DashScope
```

### 场景分层

客户端以 `Assets/Scenes/Bootstrap/Bootstrap.unity` 为运行入口，通过 Additive 加载公共系统和内容场景。

| 层级 | 主要内容 | 实现入口 |
| --- | --- | --- |
| 启动层 | 初始化、内容加载、场景切换与系统对象管理 | `SceneBootstrapLoader` |
| 系统层 | XR Rig、输入、事件系统、展品查看器与语音交互 | `TemplateSystems.unity` |
| 内容层 | 建筑、展品、碰撞代理、出生点和导航目标 | `Assets/Scenes/Rooms/` 及各内容场景 |

`SceneBootstrapLoader` 在加载内容后绑定交互管理器，处理重复的 EventSystem 和 XRInteractionManager，并根据出生点放置用户。内容场景通过 `SceneSpawnPoint` 与 `VoiceNavigationTarget` 接入统一的落位和导航逻辑。

### 展品交互

```text
XR 射线选择
  → ExhibitSelectable
  → ExhibitItem 展品数据
  → ExhibitViewerManager / ExhibitDisplayZoneController
  → 展示图片、模型与说明
```

`ExhibitItem` 保存展品 ID、名称、描述、显示类型和展示资源。交互组件负责响应选择，查看器负责呈现内容；展品信息也会作为语音问答上下文发送给后端。

### 语音处理

```text
VoiceRecorder 录制 WAV
  → VoiceApiClient 上传音频与 scene_context
  → 后端 STT 转写与文本清理
  → 指令识别，或结合 RAG 与会话历史回答
  → 返回文本、音频地址与结构化 command
  → VoiceInteractionController 展示并播放
  → VoiceCommandExecutor 执行导航、场景切换或导览操作
```

录音采样率默认为 `16000 Hz`，前端以 `multipart/form-data` 调用 `/api/ask-by-audio`。导航与导览指令通过规则识别生成结构化命令；知识问答由模型服务处理。

## 技术栈

| 部分 | 技术与版本 |
| --- | --- |
| Unity | `2022.3.57f1c2`，Android Build Support |
| XR | PICO Integration `3.1.2`，XR Interaction Toolkit |
| 空间呈现 | Gaussian Splatting `1.1.1`、Mesh、碰撞代理 |
| 客户端 | C#、Unity Input System、UGUI、TextMesh Pro |
| 后端 | Python、FastAPI、Uvicorn、Pydantic |
| AI 服务 | DashScope：STT、Chat、TTS、Embedding |
| 知识与会话 | PostgreSQL / pgvector、Redis、内存会话 |
| 工程工具 | Docker Compose、源码发布检查 |

## 本地开发

获取 Unity 版本的客户端与配套后端源码：

```bash
git clone https://github.com/xtt-learner/ShuZhuBaNan-Unity.git
cd ShuZhuBaNan-Unity
```

目录结构：

```text
ShuZhuBaNan-Unity/
├── unity/       # Unity C# 组件、项目与依赖配置
├── backend/     # FastAPI 服务、配置模板与部署脚本
├── docs/        # 架构、内容接入与组件说明
├── tools/       # 发布文件检查
└── tests/       # 数据排除与密钥检查测试
```

### Unity 客户端

使用 Unity Hub 以 `2022.3.57f1c2` 打开 `unity/`，等待包依赖恢复。源码包保留交互、查看器、录音、协议和场景调度代码；本地内容工程提供 Bootstrap、TemplateSystems、房间场景及展示资源，接入方式见 [本地内容接入](docs/LOCAL_CONTENT.md)。

Gaussian Splatting、AutoLOD 和 UnityMeshSimplifier 通过固定提交的 Git 依赖获取。需要部署 PICO 时，在本地安装 PICO Integration `3.1.2` 并配置 XR Loader。SDK 安装与内容资产独立于源码目录维护。

接入本地场景后，从 `Bootstrap.unity` 进入，通过 `SceneBootstrapLoader.defaultContentSceneName` 选择内容场景，在 Build Settings 中启用启动场景、系统场景与目标房间。Android 打包环境安装 Android Build Support、SDK/NDK 和 OpenJDK。

## 运行语音后端

以下命令使用 Windows PowerShell，Python 开发环境可使用 `3.13`。

```powershell
cd backend
python -m venv .venv
.\.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
Copy-Item .env.example .env
```

### 本机语音问答

在 `.env` 中设置以下字段，模型参数沿用模板：

```dotenv
DASHSCOPE_API_KEY=your-dashscope-api-key
MOCK_OPENAI=false
PUBLIC_BASE_URL=http://127.0.0.1:8000
SESSION_BACKEND=memory
RAG_ENABLED=false
```

启动服务：

```powershell
python -m uvicorn app.main:app --host 0.0.0.0 --port 8000
```

访问 [健康检查](http://127.0.0.1:8000/health)、[API 文档](http://127.0.0.1:8000/docs) 或 [文字与语音调试页](http://127.0.0.1:8000/debug/local-voice)。Unity 的 `VoiceApiClient.baseUrl` 指向同一服务地址。

### 无密钥接口联调

在 `.env` 中设置：

```dotenv
MOCK_OPENAI=true
SESSION_BACKEND=memory
RAG_ENABLED=false
```

Mock 模式返回模拟转写与回答，TTS 生成接口联调用的占位文件。测试实际音频播放时切换至真实语音服务。

### PICO 连接后端

| 连接方式 | 配置 |
| --- | --- |
| USB | 执行 `adb reverse tcp:8000 tcp:8000`，客户端 `baseUrl` 与后端 `PUBLIC_BASE_URL` 均使用 `http://127.0.0.1:8000` |
| 局域网 | 两端均使用后端电脑的局域网地址，例如 `http://192.168.1.10:8000`，并允许设备访问端口 `8000` |

头显首次使用语音功能时需要授予麦克风权限。

### Redis 与 RAG

后端提供 FastAPI、Redis 与 PostgreSQL/pgvector 三服务 Compose 配置。在后端目录复制并填写 `.env.example` 后，使用模板中的容器服务名配置：

```dotenv
SESSION_BACKEND=redis
REDIS_URL=redis://redis:6379/0
RAG_ENABLED=true
PG_HOST=postgres
PG_PORT=5432
RAG_TABLE=pengshi_rag
RAG_EMBED_MODEL=text-embedding-v3
```

```powershell
docker compose up -d --build
```

将自行准备的 DBF/DBT 知识文件放在本地 `backend/data/`，PostgreSQL 就绪后导入并生成向量：

```powershell
docker compose exec backend python scripts/import_pengshi_dbf.py --dbf data/pengshi_rag.dbf --dbt data/pengshi_rag.dbt
docker compose exec backend python scripts/backfill_embeddings.py --table pengshi_rag --expected-dim 1024
```

导入脚本读取指定的本地 DBF/DBT 文件并建立知识表；回填脚本调用 Embedding 服务生成 `1024` 维向量。查询时执行向量相似度检索与阈值筛选，将知识片段、场景信息和会话历史组织到问答提示词中。

后端若直接运行在宿主机，数据库连接改用宿主机地址和 Compose 映射端口：PostgreSQL `5433`、Redis `6380`。完整参数见 [后端知识与讲解接入](docs/LOCAL_CONTENT.md#后端知识与讲解)。

## API 与前后端协议

| 方法 | 路径 | 用途 |
| --- | --- | --- |
| `GET` | `/health` | 服务状态 |
| `POST` | `/api/ask-by-audio` | 录音上传、转写、回答、命令识别与可选 TTS |
| `POST` | `/api/chat` | 文本问答 |
| `POST` | `/api/stt` | 音频转写 |
| `POST` | `/api/tts` | 文本语音合成 |
| `POST` | `/api/tour-narration/tts` | 按场景读取讲解文本并合成语音 |
| `POST` | `/api/rag/retrieve-test` | 查看知识检索结果 |

`/api/ask-by-audio` 接收 `audio`、`session_id`、`scene_context` 和 `enable_tts`。`scene_context` 为 JSON 字符串，包含当前场景及展品信息。以下为导航请求的响应示例，音频文件名由服务生成：

```json
{
  "success": true,
  "user_text": "带我去前门大厅",
  "answer_text": "好的，正在带你去前门大厅。",
  "session_id": "visitor-session",
  "audio_url": "/temp/tts/generated.wav",
  "mime_type": "audio/wav",
  "command": {
    "type": "navigate_to",
    "params": {
      "target_name": "前门大厅",
      "target_type": "scene"
    },
    "confidence": 0.92
  },
  "meta": { "duration_ms": 1200, "extra": {} }
}
```

前端根据 `command.type` 分发操作，通过场景路由、目标名称及别名解析导航位置；回答文本和音频由同一交互控制器呈现。

## 代码导航

| 路径 | 主要职责 |
| --- | --- |
| `unity/Assets/Scripts/SceneLoading/` | 启动入口、多场景加载、共享系统管理 |
| `unity/Assets/Scripts/Systems/` | 出生点等系统元数据 |
| `unity/Assets/script/Exhibit*.cs` | 展品数据、选择、查看器与展示面板 |
| `unity/Assets/script/Voice*.cs` | 录音、网络协议、场景上下文与命令执行 |
| `unity/Assets/script/CourtyardHighlight*.cs` | 建筑高亮与结构讲解 |
| `unity/Assets/script/XR/` | XR 交互与设备适配 |
| `backend/app/routers/` | HTTP 接口 |
| `backend/app/services/` | STT、Chat、TTS、指令、RAG 与会话 |
| `backend/app/models/` | 请求与响应模型 |
| `backend/scripts/` | 知识导入、向量回填、启动与接口检查 |

## 扩展内容

### 新增房间

1. 在本地内容工程中复制房间模板场景，加入该工程的 Build Settings。
2. 放入建筑模型或 Gaussian 资源，配置碰撞代理与 `SceneSpawnPoint`。
3. 在公共系统场景的 `VoiceCommandExecutor.sceneRoutes` 中配置场景名、显示名称、别名与出生点。
4. 从 Bootstrap 启动，检查加载、落位和跨场景导航。

房间复用 `TemplateSystems` 中的 XR、语音、事件系统与查看器。

### 新增展品

1. 在本地场景中为展品代理配置 Collider、XRSimpleInteractable 与 `ExhibitSelectable`。
2. 配置 `ExhibitItem` 的 ID、名称、描述及图片或模型资源。
3. 配置 `VoiceNavigationTarget` 的名称、别名和到达位置。
4. 通过 XR 选择展品，检查展示内容与问答上下文。

### 新增讲解与语音命令

- 场景讲解：在本地讲解目录添加与 Unity 场景同名的 `.txt` 文件，并通过 `TOUR_TEXT_DIR` 指向该目录。
- 知识问答：向知识表补充内容后，执行 Embedding 回填。
- 交互命令：在后端 `command_service.py` 添加识别规则，并在客户端 `VoiceCommandExecutor` 中接入对应处理。

## 开发检查

后端运行后，可在另一个已激活虚拟环境的终端执行：

```powershell
python scripts/test_api.py --base-url http://127.0.0.1:8000
python scripts/test_api.py --base-url http://127.0.0.1:8000 --audio sample.wav
```

第一条检查健康状态、文本问答与 TTS；第二条增加 STT 和完整音频问答请求。`sample.wav` 使用自行准备的音频，真实识别链路采用 `16 kHz`、单声道、PCM16 WAV。

客户端从 Bootstrap 检查场景加载、XR 射线选择、展品展示、录音问答、导航落位和导览停止操作。

## 发布检查

在统一目录根部运行：

```powershell
python -B tools/check_release.py
python -B -m unittest discover -s tests -v
```

检查器采用源码白名单，拒绝数据、媒体、原始场景、归档、真实环境文件、嵌套仓库和常见密钥格式。`.gitignore` 同时排除本地数据；初始化独立 Git 仓库后，可使用 `python -B tools/check_release.py --staged` 检查实际暂存内容。

## 文档与许可

- [本地内容与知识库接入](docs/LOCAL_CONTENT.md)
- [多场景架构](docs/MULTISCENE_ARCHITECTURE.md)
- [场景协同开发](docs/SCENE_COLLABORATION_GUIDE.md)
- [第三方组件](docs/THIRD_PARTY.md)
- 自有代码使用 [MIT License](LICENSE)。
