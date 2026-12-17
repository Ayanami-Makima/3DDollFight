# 在 Windows 上构建和运行

所有命令在仓库根目录用 PowerShell 执行。建议先跑离线回放，再接入相机。

## 一、构建离线回放

准备 Windows 10/11 x64、Unity 6000.3.27f2 和 Windows Build Support，使用支持 Direct3D 11 的显卡。可在导入前用 Python 3.10 或更高版本检查资源。

```powershell
git lfs pull
python tools/check_project.py
```

1. 用 Unity Hub 打开 `unity`。UniVRM 依赖来自 [Vendor](../unity/Vendor)，首次打开还要解析 Unity 官方包。
2. 打开 `Assets/Scenes/DollFight.unity`，点击 Play。编辑器读取 `StreamingAssets/DollFight` 下的对局和两名玩家的动作。
3. 选择 **DollFight → Build Windows Demo**，生成 `outputs/arcade-select/DollFight.exe`。命令行构建可将 `DOLLFIGHT_UNITY_EDITOR` 设为 Unity.exe 的完整路径，并运行下面的命令。

```powershell
& $env:DOLLFIGHT_UNITY_EDITOR -batchmode -force-d3d11 -quit -projectPath "$PWD\unity" -executeMethod DollFight.Editor.DemoBuild.BuildWindows -logFile "$PWD\build.log"
```

首次导入 GLB 时，UniGLTF 需要使用着色器转换材质。保留图形设备，等工程导入完成。构建器会检查 StageCraft 模型，尝试重新导入缺少预制体的 GLB。成功日志包含 `DOLLFIGHT_BUILD_OK`。

```powershell
.\outputs\arcade-select\DollFight.exe -force-d3d11 -dollfightReplay -dollfightSkipSelection -dollfightStage cloud
```

去掉 `-dollfightSkipSelection` 可从选场和选角开始。五个场地依次为雾港夜擂 `underground`、余烬钟楼 `saint-maurice`、风暴星台 `cloud`、临水土俵 `dohyo` 和星盘石厅 `orrery`。钟楼与星台保留了可选的 `church.spz` 和 `cloud.spz` 扫描加载能力。仓库提供内置的场地模型，未附这两份扫描。

## 二、接入 Astra

双人模式每人一台 Orbbec Astra，单人练习只需一台。准备对应的 USB 驱动、有效的骨骼追踪授权、Astra SDK 2.1.3、Visual Studio C++ x64 工具、Windows SDK、CMake 和 uv。运行环境需要 .NET Framework 4.8 与 Visual C++ 2015–2022 x64 运行库。

```powershell
$env:ASTRA_SDK_ROOT = 'C:\SDK\astra-sdk-2.1.3'
.\integrations\astra-unity-bridge\Build-Bridge.cmd
.\tools\hand_tracking\install.cmd
.\tools\launcher\Build-Launcher.ps1
```

- 将示例路径改为含 `include`、`lib`、`bin` 的 SDK 目录。已有实验室环境也可以设置 `ASTRA_LAB_ENV`，脚本会查找其下的 `astra/sdk`。
- 有独立授权文件时，将 `ASTRA_BODY_LICENSE` 指向该文件，或放在 `Licenses/astra-body-license.txt`。授权文件和机器配置留在本地。
- `install.cmd` 创建独立的 Python 3.10 环境，安装 [跟踪依赖](../tools/hand_tracking/requirements.txt) 并通过 Git LFS 拉取手部和姿态模型。根目录的 `.venv` 用于评测。
- 构建启动器前先完成第一节的 Unity 构建。双击根目录生成的 `DollFight.exe` 启动双人模式。`.\DollFight.exe -dollfightSingleCamera` 启动单摄练习，`.\DollFight.exe -dollfightReplay` 打开回放。
- 在编辑器内调试相机时，可打开 `Assets/AstraUnity/DualCameraGame.unity` 或 `Assets/AstraUnity/SingleCameraGame.unity`。运行时会启动桥接和跟踪进程。

选好场地和角色后，每名玩家面对自己的相机，让上半身和一只手掌同时入镜。双方就绪后，自然站立完成三秒倒数。技能动作与保持时间见 [论文表 2-1](https://ayanami-makima.github.io/3DDollFight/report/3DDollFight.pdf#page=4)。

| 按键 | 功能 |
| --- | --- |
| F1 / Shift+F1 | 切换双路相机与骨架画面 / 查看连接、校准和跟踪状态 |
| V | 切换第一人称小窗 |
| 空格 | 暂停或继续离线回放 |
| R / T | 结算后再来一局 / 返回选角 |
| Esc | 打开设置或返回上一步 |
| F2 | 在实时对局中开始或结束同步录制 |

## 三、录制与导出

录制前将 `DOLLFIGHT_FFMPEG` 指向 `ffmpeg.exe`，或将 FFmpeg 加入 PATH。按 F2 开始录制，再按一次结束。等待导出完成后再退出程序。每次录制单独保存在 `Recordings` 下的时间戳目录。

[原生采集端](../integrations/astra-unity-bridge/native/record_depth.hpp) 记录深度帧，[Unity](../unity/Assets/AstraUnity/Runtime/AstraLivePlayer.Recording.cs) 同步游戏画面和音频，[导出脚本](../tools/hand_tracking/export_depth.py) 读取 `sync.csv` 和 `depth.d16`，生成 `mapping.mp4` 等文件。可从指定视频帧提取两张 16 位毫米深度图。

```powershell
$take = Get-ChildItem .\Recordings -Directory | Sort-Object Name -Descending | Select-Object -First 1
.\tools\hand_tracking\.venv\Scripts\python.exe tools\hand_tracking\export_depth.py $take.FullName --extract 30
```

## 四、验证和打包

Unity 的 Test Runner 中选择 EditMode，运行 `DollFight.Humanoid.Tests`。双路模拟自检会在编辑器中重建测试场景，建议在独立的验证副本中运行。它检查两路接收端口、骨架和断连行为，无需连接真机。

```powershell
.\integrations\astra-unity-bridge\Verify-Bridge.ps1 -UnityEditor $env:DOLLFIGHT_UNITY_EDITOR -WithGraphics
uv run --locked python tools/stage_art/test_stage_bearings.py
uv run --locked --with-requirements tools/hand_tracking/requirements.txt python -m pytest -q tools/hand_tracking/tests
```

需要本地可移动程序时，在完成前两节后执行下列命令。选择尚未使用的 ZIP 文件名和解压目录。校验器核对 SHA-256 清单、从包内 Python 启动两个 MediaPipe 模型，并接收六帧模拟骨架。

```powershell
.\tools\hand_tracking\.venv\Scripts\python.exe tools\launcher\package_windows.py --output outputs\DollFight.zip
Expand-Archive .\outputs\DollFight.zip -DestinationPath .\outputs\preview
uv run --locked python tools/launcher/verify_windows.py outputs/preview/DollFight
```
