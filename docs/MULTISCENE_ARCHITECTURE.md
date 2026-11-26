# 多场景架构

公共能力与内容分离：

```text
Bootstrap
  └─ SceneBootstrapLoader
       ├─ TemplateSystems：XR、输入、事件、语音、查看器
       └─ Content Scene：建筑、展品、碰撞、出生点、导航目标
```

`SceneBootstrapLoader` 使用 Additive 加载，完成交互管理器绑定、重复事件系统处理与用户落位。`SceneSpawnPoint` 描述场景出生点；`VoiceNavigationTarget` 通过 ID、显示名称、别名与到达锚点提供统一导航目标。

`VoiceInteractionController` 采集场景和展品上下文；`VoiceApiClient` 调用 FastAPI；`VoiceCommandExecutor` 解析返回命令并执行本地导航、换场景、讲解或导览停止。

`ExhibitItem` 保存展品数据，`ExhibitSelectable` 接收 XR 选择，查看器和展示区控制器呈现对应内容。

源码位置与接口协议见 [README](../README.md)。场景文件与展示资源通过 [本地内容工程](LOCAL_CONTENT.md) 接入。
