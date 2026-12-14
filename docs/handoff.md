# DollFight 项目交接

## 启动与重建

在 Windows 克隆 `main` 后，从仓库根目录运行以下命令。Git LFS 提供 Windows Player 和 Unity 二进制素材。

```powershell
git lfs install
git lfs pull
.\Play-DollFight-Unity.cmd -dollfightReplay
```

离线回放可直接体验标题页、选场、选角与对局。连接两台 Astra 后，双击根目录 `DollFight.exe`。单摄练习在 Unity 中打开 `Assets/AstraUnity/SingleCameraGame.unity`。双摄标定和桥接依赖见[体感操作说明](../使用说明.md)与[Astra 桥接说明](../integrations/astra-unity-bridge/README.md)。

本机使用 Unity **6000.3.27f1** 和 Windows Build Support。根目录启动器优先加载 `Game/`，找不到该目录中的游戏时使用 `outputs/arcade-select/`。本地融合版用 `Game/` 保存新构建，保留原有输出。从源码重建时，在根目录创建 `Game/`，用 Unity 的 **DollFight → Build Windows Demo** 构建，再执行 `./tools/launcher/Build-Launcher.ps1`。 默认使用 Direct3D 11 和无边框全屏。可选的高斯扫描需要 Direct3D 12，可用 `DollFight.exe -force-d3d12` 启动。

## 游戏流程

1. 标题页按 Enter 或 Space 开始。
2. 滚轮、拖动或左右方向键 切换场地，Enter 进入选角。
3. 为两位玩家选择并确认角色，点击「开始对战」。双摄模式中 P1、P2 分别跟随角色平举双臂，绑定完成后进入倒数。
4. 对战中用 T 返回选角。真人报幕覆盖第一、第二和决胜回合以及 Fight。角色名和场地专名需另录。

| 场地 | ID |
| --- | --- |
| 雾港夜擂 | `underground` |
| 余烬钟楼 | `saint-maurice` |
| 风暴星台 | `cloud` |
| 临水土俵 | `dohyo` |
| 星盘石厅 | `orrery` |

五座场地的模型和预览图都在 Unity 工程内。余烬钟楼和风暴星台在缺少原始扫描时使用随仓库提供的场景模型。若需要扫描版观感，可按[地图恢复说明](map-assets.md)另行恢复扫描文件。

## 维护入口

| 功能 | 位置 |
| --- | --- |
| 选角与选场 | `DuelSelectionScreen.cs`、`StageCatalog.cs` |
| 场地模型与灯光 | `DuelArenaScenery.cs`、`DuelArtDirection.cs`、`StageCraftSet.cs` |
| 报幕与音乐切换 | `DuelSoundscape.cs` |
| 可再生成的场地模型 | [场地工具说明](../tools/stage_art/README.md) |
| 音频素材与署名 | [音乐](../unity/Assets/StreamingAssets/DollFight/BGM-CREDITS.txt) · [报幕](../unity/Assets/StreamingAssets/DollFight/ANNOUNCER-CREDITS.txt) · [音效](../unity/Assets/Resources/DollFight/Audio/SOURCES.md) |

音乐按标题页、选场地、选角色、对局切换。选角色使用重鼓版，选场地使用常规太鼓。音频、舞台模型和 Unity `.meta` 应一起提交。Windows 成品目录使用 `outputs/arcade-select`，临时录像、调试输出和试验构建留在本地。

## 复验

在 Unity Test Runner 的 EditMode 运行 `SelectionFlowTests`、`DuelMusicTests` 和 `DuelAnnouncerTests`。再从 Windows 启动器进入游戏，依次检查标题页、五张场地卡、两位玩家连续确认、逐人绑定和开局报幕。改变默认场地或资源路径后，同时验证离线回放和双摄进入对局的路径。双摄捕捉与校准需要在有两台 Astra 的机器上验收。

交接构建通过 61 项 Unity EditMode 定向测试及 6 项场地模型测试。
