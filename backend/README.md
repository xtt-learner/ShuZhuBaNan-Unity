# Voice backend

FastAPI 实现 Unity XR 的录音问答、语音合成、场景讲解、交互指令与 RAG。

在本目录创建 Python 3.13 虚拟环境，安装 `requirements.txt`，复制 `.env.example` 为 `.env`，然后运行：

```powershell
python -m uvicorn app.main:app --host 0.0.0.0 --port 8000
```

配置模板默认启用 Mock、内存会话并关闭 RAG，可在无密钥环境下联调文本与接口；真实语音服务设置 `DASHSCOPE_API_KEY` 与 `MOCK_OPENAI=false`。

- 完整部署、API 和交互链路见 [根 README](../README.md)。
- 自有知识文件和讲解文本的接入见 [本地内容说明](../docs/LOCAL_CONTENT.md#后端知识与讲解)。
- `data/`、`app/tour_texts/` 和音频输出目录仅保留空目录标记。
