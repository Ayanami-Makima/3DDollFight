# 数据与素材来源

## 动作与模型

- [CMU Graphics Lab Motion Capture Database](http://mocap.cs.cmu.edu/) 提供离线动作。每份 [转换后的片段](../data/samples) 都记录了来源文件哈希与采样参数。[转换脚本](../tools/convert_cmu.py) 从本地 `data/raw/cmu` 读取原始 ASF 和 AMC。
- JIA RAN 与 XIAO QIAO 使用团队提供的模型。原始文件、处理流程与许可声明分别保存在 [TripoB9E9](../unity/Assets/Art/TripoB9E9/provenance.json) 和 [TeamCharacter](../unity/Assets/Art/TeamCharacter/provenance.json)。原始档案未附统一许可声明。
- Darkness Shibu 和 Sendagaya Shino 来自 pixiv 的 VRoid 模型。运行时文件及角色 ID 以 [Characters.json](../unity/Assets/Resources/DollFight/Characters.json) 为准。[回放来源](../unity/Assets/StreamingAssets/DollFight/provenance.json) 记录生成动作时的模型与配置。
- 手部与朝向跟踪使用 MediaPipe 的 [Hand Landmarker](https://ai.google.dev/edge/mediapipe/solutions/vision/hand_landmarker) 和 [Pose Landmarker Lite](https://ai.google.dev/edge/mediapipe/solutions/vision/pose_landmarker)。两份 Tasks 模型保存在 [跟踪模型目录](../tools/hand_tracking/models)。

## 画面、声音与依赖

| 资源 | 来源与声明 |
| --- | --- |
| 场景道具和纹理 | [场地建模与 Poly Haven 素材](../tools/stage_art/README.md) · [贴图署名](../unity/Assets/Resources/DollFight/Textures/ATTRIBUTION.md) |
| 技能特效和字体 | [特效素材](../unity/Assets/Resources/DollFight/UltimateMaterials/SOURCES.md) · [本地字体](../unity/Assets/Resources/DollFight/Fonts/ATTRIBUTION.md) |
| 音频 | [背景音乐](../unity/Assets/StreamingAssets/DollFight/BGM-CREDITS.txt) · [播报](../unity/Assets/StreamingAssets/DollFight/ANNOUNCER-CREDITS.txt) · [接触音效](../unity/Assets/Resources/DollFight/Audio/SOURCES.md) |
| 导入与渲染 | [UniVRM 许可](../unity/Vendor/UniVRM-LICENSE.txt) · [Gaussian Splatting 上游与修改记录](../unity/Packages/org.nesnausk.gaussian-splatting/DOLLFIGHT-UPSTREAM.md) |
| 项目图片 | [项目展示页](https://ayanami-makima.github.io/3DDollFight/) 中的实机对战画面和课程论文图 1-2 |

各项素材保留各自的许可与署名。Astra SDK、驱动、设备授权和 FFmpeg 由运行环境提供。
