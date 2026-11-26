# 内容协同开发

系统维护者负责 `SceneBootstrapLoader`、XR 交互、Viewer、Voice 与公共系统场景；内容开发者负责私有内容工程中的模型、展品、碰撞、导航点与讲解。

新增房间时复用系统层，并配置内容场景的 `SceneSpawnPoint` 与 `VoiceNavigationTarget`。新增展品时配置 `ExhibitItem`、`ExhibitSelectable` 和 XR 选择组件。

语音跨场景导航同时配置客户端 `VoiceCommandExecutor.sceneRoutes` 与后端命令规则。场景讲解文件与场景名保持一致。

从 Bootstrap 联调，依次检查：落位、射线选择、查看器、录音问答、语音跳转和导览停止。场景、模型和知识内容保存在本地内容工程，统一源码目录只提交组件与配置。
