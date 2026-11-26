# 第三方组件

| 组件 | 获取方式 |
| --- | --- |
| Unity 官方包、XR Interaction Toolkit | Unity Package Manager；版本见 `unity/Packages/manifest.json` 和锁文件 |
| UnityGaussianSplatting | 官方仓库 `package/`，固定提交 `9310dce438da726244ace17eaf6f768826435fa4`（`v1.1.1`）；MIT |
| AutoLOD | 官方 Git 仓库，固定提交见 manifest |
| UnityMeshSimplifier | 官方 Git 仓库，固定提交见 manifest |
| PICO Integration SDK | 本地按官方方式安装 `3.1.2`；不在此源码包中复制分发 |
| FastAPI 等后端库 | Python 依赖安装，见 `backend/requirements.txt` |

来源：[PICO](https://github.com/Pico-Developer/PICO-Unity-Integration-SDK)、[Gaussian Splatting](https://github.com/aras-p/UnityGaussianSplatting)、[AutoLOD](https://github.com/Unity-Technologies/AutoLOD)、[UnityMeshSimplifier](https://github.com/Whinarn/UnityMeshSimplifier)。

根目录 MIT 适用于本项目自有代码与文档。第三方包按各自附带许可使用。模型、扫描、字体、音视频与知识数据由本地内容工程维护，不随源码包分发。
