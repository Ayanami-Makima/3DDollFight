# 启动、选场和双人准备

双击仓库根目录的 `DollFight.exe`。启动时桌面上只显示一只折纸鹤。游戏在后台准备好首张场地、四名角色、两侧展示镜头和可点击的封面。游戏绘制出可交互的首帧后，启动器才展开画面。默认使用全屏无边框窗口和两台独立摄像头。`Play-DollFight-Unity.cmd` 转到同一入口。`Play-SaintMaurice.cmd` 会预选余烬钟楼。

## 操作

| 步骤 | 鼠标和键盘 |
| --- | --- |
| 封面 | 点击画面，或按 Enter / Space |
| 选择场地 | 左右拖动、滚轮、场景缩略图或左右箭头切换。点「进入选角」或按 Enter 继续 |
| 选择角色 | 点击对应一侧的头像，在人物上拖动旋转。P1 用 WASD、F，P2 用方向键、小键盘 Enter。双方可选同一角色 |
| 准备 | 点击各自的「确认」，或 Tab 切换当前玩家、Enter 确认。再次点击已就绪可取消。双方就绪后再点「开始对战」 |
| 入场就绪 | P1、P2 各自在自己的摄像头前露出上半身和任意一只手掌。每人识别成功一次即可，无需按顺序或平举双臂。留在取景范围内准备倒数 |
| 返回 | Esc、鼠标右键或 Backspace 可取消准备或退回上页。绑定中按 Esc 回到选角 |
| 对战 | Space 暂停，R 重开，V 切换视角，T 返回选角，Esc 打开设置。F1 切换摄像头和骨架小窗（左下 P1、右下 P2），Shift+F1 打开摄像头诊断 |
| 整场结算 | 点击「再来一局」或按 R 保持阵容重赛。点击「更换角色」或按 T 返回选角 |

启动器默认隐藏两路 OpenCV 窗口。需要查看摄像头画面时，加 `-dollfightCameraPreview` 启动。单摄练习用 `-dollfightSingleCamera`，只绑定 P1。离线演示用 `-dollfightReplay`，不等待摄像头。

## V5 开场与胜负画面

纸鹤沿折痕飞出，纸面向两侧打开。封面的两名角色由 Unity 实时渲染，指针移动会改变人物朝向和远近景的相对位置。进入选场时，红色笔触划开封面，露出实景预览。

单回合结束时，胜负横幅显示获胜方、比分和判定原因。整场结算使用单独拍摄的角色特写，平局会同时展示两名角色。统计栏固定按 P1、P2 的顺序比较总伤害、最高连击、精准拨挡、完美闪避、头部命中、破防次数和出拳命中率。遇到缺少统计数据的旧回放，画面会保留比分和判定原因。

## 加载与进场

启动器绘制透明的折纸鹤和开场转场。`DollFightHost.exe` 在独立的顶层窗口中加载随包提供的 Unity 引擎和 `DollFight_Data`。启动器和游戏通过一次性标识完成交接。加载时，游戏窗口按最终尺寸渲染，可见区域为空。封面就绪后，启动器先绘制完整的折纸过渡，再恢复游戏窗口的可见区域。游戏连续提交两帧后，折纸展开，启动器退出。摄像头绑定留在角色确认后，启动时不需要站在镜头前。

排查启动问题时可查看 `%USERPROFILE%\AppData\LocalLow\3DDollFight\Doll Fight\Player.log`。双击顶层启动器后，`DOLLFIGHT_MENU_READY` 表示封面资源就绪，`DOLLFIGHT_MENU_LIVE` 表示游戏窗口已显示。点击或按回车后，`DOLLFIGHT_MENU_PAGE page=Stages` 记录选场页的帧号和焦点状态。

选场时，`StageVisit` 用单独的相机拍摄场景模型。缩略图沿弧线转动，拖动会改变镜头角度。选角时沿用场地画面并降低背景清晰度。角色展示台使用独立模型。拖动期间，角色朝向镜头的一面跟随指针移动。松手后短暂保留旋转惯性，确认时推近，动作连续播放。

设计参考了[《铁拳 8》介绍的实时角色与场地演出](https://blog.playstation.com/2022/09/13/tekken-8-breaks-into-a-new-generation/)和[《羊蹄山之魂》对光照、雾与环境引导的处理](https://blog.playstation.com/2025/10/23/ghost-of-yotei-tech-deep-dive/)。`tools/launcher/PaperPrint.cs` 绘制山水、标题和胜负图集，`PaperCrane.cs` 绘制纸鹤。`Build-Launcher.ps1` 负责生成图集和两个 Windows 入口。

| 角色 | 项目内的 CMU 动捕片段 | 循环长度 |
| --- | --- | --- |
| Tripo | 14_01 拳击 | 108 帧 |
| Challenger | 135_04 前踢 | 109 帧 |
| Darkness Shibu | 135_09 踏步冲拳 | 106 帧 |
| Sendagaya Shino | 135_10 手刀格挡 | 93 帧 |

选角专用的动作文件在 `Interface/<角色 ID>.json`，按 30 Hz 播放。烘焙时消除场地上的累计水平位移，在收势处对齐循环首尾。前踢用连续肢段方向传递小腿和脚的旋转，减少伸直时的翻转。对战输入和实时骨骼解算沿用原有逻辑。动作素材来自项目的 [CMU 动捕库](http://mocap.cs.cmu.edu/)样本。

进场使用 `SurfaceAssembly`。扫描前把当前视野分成 128 × 72 个小区，统计每区最近的可见表面。扫描平面穿过细节密集的建筑时放慢，通过空隙时加速。五张地图都根据当前镜头计算起点、终点和速度。场地以镜头前向的距离为轴，人物以世界坐标 Y 为轴。在真实三角面上按面积采样，每次最多保留 56,000 个落点。蒙皮顶点按当前骨骼权重换算到世界坐标。进场时额外保留程序生成的地板与建筑顶点，演出结束后释放。碎片沿弧线向面片聚拢，颜色取自同一镜头预先渲染的材质画面。少量高光沿飞行轨迹留下短尾迹。粒子关闭时仍保留几何扫描和上色。

人物的无色截面约为身高的 1.7%，其余表面使用角色自己的材质，透明衣料下方不会铺满素模。场地由近到远，天空在最后交给实景镜头。扫描展示的是已经载入内存的模型，绑定完成后清除临时演示模型。P1、P2 分别等自己的骨架，掉线重连时会重新检查绑定。

倒计时、开战字样、计时器和血条共用 `DuelPrint.png`。数字切换由回合时钟控制。大招特写开始时战斗栏收起，招式名短暂出现。血条按各自招式的命中时间回到画面。

## 换机与打包

目标环境为 Windows x64、DirectX 11、.NET Framework 4.8、VC++ 2015–2022 x64 运行库。建议安装 Windows 简体中文字体支持。完整解压后双击顶层 `DollFight.exe`，保留同级的 `Game`、`Runtime` 和 `Licenses`。离线演示运行 `Offline.cmd`，单摄练习运行 `Practice.cmd`。

体感模式需要在目标机器上安装对应的 Orbbec USB 驱动，按设备和 SDK 要求提供有效授权。支持 `Licenses/astra-body-license.txt` 或环境变量 `ASTRA_BODY_LICENSE` 指向授权文件。包内不含个人授权、调试日志、摄像头图片和实验记录。运行时使用自带的 Python、识别脚本、手部模型与 Astra 桥接程序。目标机无需安装 Unity 编辑器、开发环境或系统 Python。

重建启动器的开发机需要 Visual Studio 的 C++ x64 构建工具和 Windows SDK。使用项目 Python 环境烘焙动作，准备好 Unity Windows Player、识别虚拟环境、手部模型和桥接程序的 Release 版本后，可在仓库根目录执行以下命令。打包脚本拒绝覆盖已有文件，请为每个版本指定独立的输出文件名。

```powershell
& .venv/Scripts/python.exe tools/launcher/bake_performances.py
& ./tools/launcher/Build-Launcher.ps1
& tools/hand_tracking/.venv/Scripts/python.exe tools/launcher/package_windows.py --output outputs/releases/DollFight-V5.zip
Expand-Archive -LiteralPath outputs/releases/DollFight-V5.zip -DestinationPath 'outputs/releases/换机 验证'
& .venv/Scripts/python.exe tools/launcher/verify_windows.py 'outputs/releases/换机 验证/DollFight'
```

验证脚本检查文件哈希、独立 Python 搜索路径、识别模型加载和模拟骨架收发。脚本只收发本机回环数据，不会打开摄像头。使用模拟输入无法验证另一台电脑的 USB 驱动、图像顺序、设备授权或真实识别效果。

## 场地与构建

| ID | 场地 | Unity 场景 |
| --- | --- | --- |
| `underground` | 雾港夜擂 | DollFight |
| `saint-maurice` | 余烬钟楼 | SaintMauriceDuel |
| `cloud` | 风暴星台 | CloudDuel |
| `dohyo` | 临水土俵 | DollFight |
| `orrery` | 星盘石厅 | DollFight |

实时地标镜头无法创建时使用 `DollFight/StageSets/Previews/<id>` 里的预览图。教堂和云台缺少可选扫描时，游戏使用随项目提供的场景模型。详见[地图恢复说明](map-assets.md)。

根目录启动器优先加载 `Game/`，找不到该目录中的游戏时使用 `outputs/arcade-select/`。本地融合版用 `Game/` 保存新构建，保留原有输出。从源码重建时，在根目录创建 `Game/`，用 Unity 的 **DollFight → Build Windows Demo** 构建，再执行 `./tools/launcher/Build-Launcher.ps1`。 默认使用 Direct3D 11 和无边框全屏。可选的高斯扫描需要 Direct3D 12，可用 `DollFight.exe -force-d3d12` 启动。启动器构建时会生成独立入口 `DollFightHost.exe`，并用 `DuelPrint.cs` 绘制战斗图集。战斗图集、标题图、标志和封面保存在 `unity/Assets/StreamingAssets/DollFight/Interface`，构建启动器时也会同步到本机玩家目录。

如果取回的是已转换的 `church.spz` / `cloud.spz`，直接放回[清单](../data/environments/restore-manifest.json)对应位置，用 `Start-Unity.cmd` 打开工程即可使用已有场景；无需原始 SOG / PLY，也无需再次转换或 Create 场景。地图和预览图恢复后、规则或动作更新后，都需重新构建才能更新独立程序。

## Cloud 原始数据与平台标定

第三场景使用用户提供的 `cloud.ply`，默认位于仓库的上一级目录。准备脚本验证原件 SHA-256、PLY 字段和全部 **594,371 个 SH0 splats**，通过固定版本 `@playcanvas/splat-transform 3.10.3` 转为 SPZ v4，保留全部有效点。原文件不被覆盖；本地输出位于 `unity/Assets/StreamingAssets/Environments/Cloud/`，包含 `cloud.spz` 和 `provenance.json`。原扫描、转换产物与原生场地图按现有本地扫描素材规则管理。

```powershell
uv run --locked python tools/prepare_unity.py
uv run --locked python tools/prepare_cloud.py --source ..\cloud.ply
# 源文件和配置未变时复用已验证缓存；强制重新转换可追加 --force
# 仅需重新生成场景时：DollFight → Cloud → Create Cloud Duel
# 批处理入口：-executeMethod DollFight.Environments.Editor.CloudScene.CreateDuel
# 然后：DollFight → Build Windows Demo
```

需要 Node.js 22+；脚本会在本地缺少转换器时用 `npm ci` 安装固定依赖。教堂数据的准备和来源仍见[教堂场景说明](saint-maurice-scene.md)。

标定参数记录在 `data/environments/cloud.json`。支撑面取较大的金色刻纹圆台顶面，原坐标原点为 `(1.6, -2.3, -0.49210526)`，拟合法线约为 `(0.02653103, -0.05914176, 0.99789697)`。Unity 侧反射源 Y、把源 Z 轴朝上映射为 Unity Y 轴，再消除顶面倾斜，仅把环境缩放 1.75 倍，并把该原点移到世界 Y=0。角色骨架、米制位移和动作时钟保持原有契约。

不可见的平台碰撞盒大小为 `(3.2, 0.2, 2.6)`，顶面 Y=0，位于测量的 2.1 m 安全内半径内。脚本检查两路完整源动作的脚/脚趾轨迹，并加入 0.30 m 鞋体余量；浮雕表面的实际高度分布单独记录。`outputs/cloud/grounding.json` 保存扫描与源动作的校验结果。重定向后的实际鞋底通过原生截图和蒙皮采样检查。

## 开发直达与快速复验

启动器透传附加参数。普通启动从封面开始。以下命令可以直达指定场地。

```powershell
.\Play-DollFight-Unity.cmd -dollfightSkipSelection
.\Play-DollFight-Unity.cmd -dollfightStage cloud
.\Play-DollFight-Unity.cmd -dollfightStage cloud -dollfightP1 tripo-b9e9ce29 -dollfightP2 team
```

角色参数和 `-dollfightStage` 只在当前会话首次解析，之后的菜单选择不会被旧参数覆盖。已有录像、截图、基准和几何审计入口会直接进入其诊断流程。对战设置中的“下一次命中”“跳至终局”和时间轴拖动可快速查看动作与真实终结一击，无须重新播放完整一局。

```powershell
# 单张实际场地图片，无人物、接触阴影和战斗 HUD；依次替换五个场地 ID
.\Play-DollFight-Unity.cmd -dollfightStage cloud -dollfightStagePreview "$PWD\outputs\selection-review\stage-cloud-native.png" -dollfightUnattendedReview -dollfightReviewQuit

# 菜单选择、镜像、五个场地页、紧凑窗口、切入 Cloud 后定点动作和真实终结一击
.\Play-DollFight-Unity.cmd -dollfightSelectionReview "$PWD\outputs\selection-review\native" -dollfightUnattendedReview -dollfightReviewQuit
```

场地图片生成后复制到表中对应的 `unity/Assets/Resources/.../*.png`，再重新构建。贴图采用 sRGB、无 mipmaps、bilinear、clamp、最大 2048 像素。快速复验输出 `selection-grounding-report.txt`，逐脚记录由脚/脚趾蒙皮权重筛选的实际最低鞋底、脚骨高度、碰撞面高度和间距；抬脚、踢腿、腾空时的正间距应结合动作与截图判断。`selection-complete.txt` 表示流程到达真实 KO；原生视觉和接地结论需结合截图审阅。

## 旧版验证记录

2026-11-07 已通过 **22/22 项定向 Unity 测试**（`SelectionFlowTests`、`CharacterSelectionTests`），结果见 [`selection-tests.xml`](../outputs/selection-review/selection-tests.xml)。三个场地完成原生加载和空场地图捕获；Cloud 准备脚本与相关 Ruff 检查通过。新的三场地构建输出到 `outputs/arcade-select/`，构建进程正常退出。

快速原生流程完成默认/改选/镜像、三个场地页、960×640 窗口、场地返回角色页及确认 Cloud 后直接对战；没有重放完整一局。Cloud HUD 显示正确场地名，源时间 54.7 秒通过真实接触 `r1-combat-20` 结束，最终 HP **51 / 0**。截图和明确采用手工世界空间蒙皮的报告保存在 [`native-final`](../outputs/selection-review/native-final/selection-grounding-report.txt)；较早 `native` 目录中的旧截图和旧蒙皮采样已在仓库清理时移除。

在源时间 2、13.7、13.78333 和 54.7 秒共检查 **16 只脚**，从每只实际最低鞋底向下的射线均命中测量平台碰撞盒。2 秒姿态中，P1 支撑鞋底约低于碰撞面 0.25 mm，P2 两脚约为 +0.16 / −0.16 mm；P1 另一只抬脚约高 46.5 mm。动作采样的 P1 支撑鞋底间距约 14–24 mm、终结动作约 30 mm，P2 支撑鞋底约 1.3–2.4 mm；踢起的脚保留真实高度。全部源脚/脚趾轨迹在加入鞋体余量后，距安全圆台边缘的最小径向余量为 **0.708 m**。这组定点记录对应实际扫描平台、现用 TRIPO / CHALLENGER 和当前动作导出。

上述菜单验证使用原生公开接口与截图。用户停止桌面控制后未继续进行鼠标/键盘自动操作，因此不将其写作完整人工输入验收。
