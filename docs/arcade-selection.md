# 启动、选场和双人准备

双击仓库根目录的 `DollFight.exe`。透明启动窗口从游戏图标展开，收到游戏封面首帧就绪信号后淡出。默认使用全屏无边框窗口和两台独立摄像头。`Play-DollFight-Unity.cmd` 转到同一入口。`Play-SaintMaurice.cmd` 会预选余烬钟楼。

## 操作

| 步骤 | 鼠标和键盘 |
| --- | --- |
| 封面 | 点击画面，或按 Enter / Space |
| 选择场地 | 左右拖动、滚轮、缩略图或左右箭头切换。点「选择角色」或按 Enter 继续 |
| 选择角色 | 点击对应一侧的头像，在人物上拖动旋转。P1 用 WASD、F，P2 用方向键、小键盘 Enter。双方可选同一角色 |
| 准备 | 点击各自的「确认角色」，或 Tab 切换当前玩家、Enter 确认。再次点击已就绪可取消。双方就绪后再点「开始对战」 |
| 绑定 | P1、P2 依次对着自己的摄像头，跟随示范伸直双臂至肩高。看到「绑定成功」后留在取景范围内。倒数开始时回到格斗姿势 |
| 返回 | Esc、鼠标右键或 Backspace 可取消准备或退回上页。绑定中按 Esc 回到选角 |
| 对战 | Space 暂停，R 重开，V 切换视角，T 返回选角，Esc 打开设置。F1 打开摄像头诊断 |

启动器默认隐藏两路 OpenCV 窗口。需要查看摄像头画面时，加 `-dollfightCameraPreview` 启动。单摄练习用 `-dollfightSingleCamera`，只绑定 P1。离线演示用 `-dollfightReplay`，不等待摄像头。

## 场地与构建

| ID | 场地 | Unity 场景 |
| --- | --- | --- |
| `underground` | 雾港夜擂 | DollFight |
| `saint-maurice` | 余烬钟楼 | SaintMauriceDuel |
| `cloud` | 风暴星台 | CloudDuel |
| `dohyo` | 临水土俵 | DollFight |
| `orrery` | 星盘石厅 | DollFight |

`StageCatalog` 从 `DollFight/StageSets/Previews/<id>` 读取预览。教堂和云台缺少可选扫描时，游戏使用随项目提供的场景模型。详见[地图恢复说明](map-assets.md)。

游戏主体由 Unity 菜单 **DollFight → Build Windows Demo** 生成到 `outputs/arcade-select`。Windows 启动器用 PowerShell 运行 `./tools/launcher/Build-Launcher.ps1` 重建。标题图、标志和封面保存在 `unity/Assets/StreamingAssets/DollFight/Interface`，构建启动器时也会同步到本机玩家目录。

如果取回的是已转换的 `church.spz` / `cloud.spz`，直接放回[清单](../data/environments/restore-manifest.json)对应位置，用 `Start-Unity.cmd` 打开工程即可使用已有场景；无需原始 SOG / PLY，也无需再次转换或 Create 场景。地图和预览图恢复后、规则或动作更新后，都需重新构建才能更新 `outputs/` 中的独立程序。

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
