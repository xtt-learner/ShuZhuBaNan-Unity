# 本地内容接入

代码与内容分开维护。统一目录包含客户端组件、后端服务与配置模板，原项目中的场景、模型、素材和知识库继续保留在私有本地工程。

## Unity 内容工程

最直接的开发方式是在现有内容工程中使用 `unity/Assets/script/`、`unity/Assets/Scripts/` 的组件，以及 `unity/Packages/` 的依赖配置。保留 C# 文件旁的 `.meta`，场景中的组件 GUID 即可延续。

如果使用统一目录内的 `unity/` 作为开发工程，将原内容工程的 `Scenes`、`Prefabs`、`GaussianAssets`、`3dgs`、`mesh`、`images`、`video`、`Resources`、`Fonts`、`Materials`、`XR`、`XRI` 按原相对路径接入 `unity/Assets/`，并保留相应 `.meta`。这些内容目录不纳入源码版本管理。

在 Package Manager 中为 XR Interaction Toolkit `3.1.0` 导入 **Starter Assets**，并通过 `Window > TextMeshPro > Import TMP Essential Resources` 导入 TMP 基础资源。原系统场景引用了该样例的输入动作、左右手控制器预制体，以及 TMP Essentials 的字体；恢复原工程时也可按原路径保留 `Assets/Samples/XR Interaction Toolkit/3.1.0/Starter Assets/`、`Assets/TextMesh Pro/` 及对应 `.meta`。

PICO Integration 使用官方获取方式安装 `3.1.2`；SDK 嵌入目录已排除。Gaussian Splatting `1.1.1` 由固定 Git 提交恢复。

接入后完成：

1. 配置 PICO XR Loader、Input System 与 Android 平台。
2. 在 Build Settings 添加 Bootstrap、TemplateSystems 和需要的内容场景。
3. 配置 `SceneBootstrapLoader` 的系统场景及默认内容场景。
4. 为 `VoiceApiClient` 配置后端地址，按 USB 或局域网方式连接。
5. 导入中文字体与对应 TextMesh Pro 字体资源，配置展品模型、过渡视频和讲解音频。

源码包的 Build Settings 初始场景列表为空，由本地内容工程维护实际场景清单。

## 后端知识与讲解

默认配置使用 Mock、内存会话和关闭的 RAG，不需要导入知识数据。

- 讲解文本：在本地准备与 Unity 场景同名的 `.txt`，通过 `.env` 的 `TOUR_TEXT_DIR` 指向该目录。路径可位于仓库之外。
- DBF/DBT：放置于本地 `backend/data/`，导入时通过 `--dbf`、`--dbt` 显式指定文件。
- Embedding：导入后使用 `scripts/backfill_embeddings.py` 生成向量，需要配置自己的服务密钥。
- 音频：上传与合成文件写入 `TEMP_DIR`，不纳入版本管理。

Compose 的配置与数据文件由本地目录挂载，数据库端口为宿主机 PostgreSQL `5433`、Redis `6380`；容器内部使用 `postgres:5432` 和 `redis:6379`。

命令行导入脚本读取终端环境变量；使用 `docker compose exec backend ...` 时由 Compose 注入 `.env`。直接从 Python 终端运行脚本时，应先设置对应 `PG_*` 和 `DASHSCOPE_API_KEY` 环境变量。

## 提交边界

`.gitignore` 默认只放行源码、指定配置和文档。数据在本地可用，提交前以 `tools/check_release.py --staged` 检查索引中的实际文件与字节。该命令须在未来初始化的独立统一仓库根目录执行。

Docker 构建只复制服务源码和依赖清单；知识文件、真实 `.env`、运行音频与数据库不进入镜像构建内容。
