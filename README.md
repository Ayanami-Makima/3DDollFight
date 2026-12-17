# 3DDollFight

**A Two-Player Fighting Game Driven by 3D Motion Tracking**

[项目演示](https://ayanami-makima.github.io/3DDollFight/) · [课程论文 PDF](https://ayanami-makima.github.io/3DDollFight/report/3DDollFight.pdf) · [Windows 构建与相机接入](docs/windows.md) · [实验复现](evaluation/README.md)

![3DDollFight 对战画面](docs/match.webp)

两名玩家各自面对一台 Orbbec Astra。前后迈步控制距离，张掌格挡，手臂和手指动作触发技能。系统将深度相机的 19 个身体关节与 RGB 图像中每只手的 21 个关键点融合，驱动 Unity 角色。短时遮挡时，姿态预测器补全缺失的关节。工程包含四名角色、五个场地和一段可离线回放的对局。

## 快速开始

安装 Git LFS 后克隆仓库。下文命令均从仓库根目录运行。

```powershell
git lfs install
git clone https://github.com/Ayanami-Makima/3DDollFight.git
cd 3DDollFight
git lfs pull
```

**观看回放**　用 Unity Hub 打开 [unity](unity) 目录，编辑器版本为 `6000.3.27f2`。打开 `Assets/Scenes/DollFight.unity`，点击 Play。首次导入需要 Unity 解析官方依赖包。离线模式使用仓库中的动作数据，无需相机。

**运行评测**　安装 uv 后运行以下命令。姿态验证只用 CPU、NumPy 和仓库中的动作片段，无需 Unity、PyTorch 或硬件。

```powershell
uv sync --locked
uv run --locked python tools/pose_prediction/validate_cmu.py
uv run --locked pytest -q
```

## 从论文查代码

![图 1-2　双路 RGB-D 输入、姿态估计与游戏驱动流程](docs/pipeline.webp)

| 论文章节 | 实现入口 | 负责内容 |
| --- | --- | --- |
| 图 1-2、3.1 | [Astra C++ 桥接](integrations/astra-unity-bridge/native) | 双路采集、腕部深度、关节包与同步录制 |
| 3.2–3.3 | [AstraLivePlayer](unity/Assets/AstraUnity/Runtime/AstraLivePlayer.cs) · [AstraBodyRetarget](unity/Assets/AstraUnity/Runtime/AstraBodyRetarget.cs) | 站姿校准、骨骼重定向和前后位移 |
| 3.4、附录 C | [训练和评测](tools/pose_prediction) · [PoseResidualMlp](unity/Assets/AstraUnity/Runtime/PoseResidualMlp.cs) · [AstraPoseEstimator](unity/Assets/AstraUnity/Runtime/AstraPoseEstimator.cs) | 多时域残差预测、时序稳定和 C# 在线推理 |
| 3.5–3.6 | [手部与朝向跟踪](tools/hand_tracking) | MediaPipe 手部关键点、手指弯曲和身体朝向 |
| 3.7–3.9、第 5 章 | [对战运行时](unity/Packages/com.dollfight.humanoid/Runtime) | 手势识别、受击、格挡、技能与回合结算 |
| 4.5–4.6、附录 D | [第一人称视角](unity/Packages/com.dollfight.humanoid/Runtime/FirstPersonBody.cs) · [足底接触](unity/Packages/com.dollfight.humanoid/Runtime/AvatarSoleContact.cs) | 视角切换、脚底对齐与接触几何 |
| 附录 A、B | [场地](unity/Packages/com.dollfight.humanoid/Runtime/StageCatalog.cs) · [角色](unity/Assets/Resources/DollFight/Characters.json) | 场地入口、角色属性和技能配置 |

[离线骨架与对战代码](src/dollfight) 负责动作转换、关节映射和回放导出。[场景工具](tools/stage_art) 用于生成场地网格和水面贴图。[Windows 启动器](tools/launcher) 负责选择运行模式和打包。

## 姿态预测结果

在 718 个留出的 CMU 验证窗口上，3,360 参数的 V2 模型达到 **33.37 mm** 加权平均关节位置误差。Unity 直接读取与评测一致的 [模型权重](data/models)。

论文图 4-2 记录的是另一个实验。对同一段双摄录制中的 403 个高速遮挡关节观测，稳定化将 V2 的 P95 误差从 **313.77 mm 降至 236.36 mm**。参考值来自主动遮挡前的 SDK 观测。数据划分、四种方法的结果与复算条件见 [实验说明](evaluation/README.md)。

## 项目成员与素材

华南理工大学未来技术学院 · 3D Vision 课程项目 · 2026 年 12 月

Yue Chu、Junming Mei、Jiajun Tu、Sicheng Wan、Tenghao Wang、Hanyu Yang

动作片段来自 CMU Graphics Lab Motion Capture Database。角色、音频、场景和第三方包的来源见 [素材说明](docs/credits.md)。
