"""Build a Windows x64 release from the standalone Player and the tracking venv.

Run with tools/hand_tracking/.venv/Scripts/python.exe after building the
Unity player and launcher. No editor installation is needed at the destination.
"""

from __future__ import annotations

import argparse
import hashlib
import os
import re
import struct
import sys
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

ROOT = Path(__file__).resolve().parents[2]
ASTRA = ROOT / "integrations/astra-unity-bridge/build/bin/Release"
TRACKING = ROOT / "tools/hand_tracking"
SITE = Path(sys.prefix) / "Lib/site-packages"
PY = Path(sys.base_prefix)
NOTES = """DOLL FIGHT    /    Windows x64

先完整解压到可写目录。保留 Game 和 Runtime 的相对位置。
双击 DollFight.exe 进入双人体感模式。每位玩家使用独立的 Astra 摄像头。
启动时会先显示一只纸鹤，准备完成后自动展开可点击的封面。
无摄像头可用 Offline.cmd 观看离线对战。Practice.cmd 用于一台设备的练习。

选场地时可用滚轮、拖动或左右方向键。点场地缩略图或「进入选角」。
点击头像切换角色，拖动模型旋转。两人分别确认后，点击开始对战。
各自面向摄像头自然站立，按屏幕提示举手确认。选图和选角时 Esc 返回上一步。
对局结算后可点击「再来一局」或「更换角色」，快捷键分别为 R 和 T。
双击启动器默认隐藏摄像头窗口。命令行可附加 -dollfightCameraPreview 或 -dollfightMute。

运行环境为 Windows 10/11 x64，需支持 DirectX 11 的显卡及系统的 .NET Framework 4.8。
建议安装中文字体支持和 Microsoft Visual C++ 2015–2022 x64 运行库。
已含游戏、动捕片段、识别脚本、Python 发行版及模型。无需安装 Unity 编辑器或系统 Python。
体感模式另需目标电脑安装对应 Orbbec USB 驱动，并具备有效的骨骼识别授权。
如需授权文件，可放在 Licenses\\astra-body-license.txt，或设置 ASTRA_BODY_LICENSE 指向它。
F1 切换双路相机画面，Shift+F1 查看连接状态。
F2 开始或结束同步录制，录制前请设置 DOLLFIGHT_FFMPEG 指向 ffmpeg.exe。
动捕数据来自 CMU Graphics Lab Motion Capture Database，片段编号为 14_01、135_04、135_09、135_10。
"""


def build(player: Path, target: Path):
    if os.name != "nt" or struct.calcsize("P") != 8 or sys.prefix == sys.base_prefix:
        raise RuntimeError("Run this script with the x64 Windows hand-tracking venv")
    version = f"python{sys.version_info.major}{sys.version_info.minor}"
    for package in ("mediapipe", "numpy", "cv2", "pygrabber"):
        if not (SITE / package).is_dir():
            raise RuntimeError(f"Missing tracking dependency {package}")
    target.parent.mkdir(parents=True, exist_ok=True)
    stage = target.with_suffix(".partial")
    manifest = {}
    with ZipFile(stage, "x", ZIP_DEFLATED, compresslevel=3) as archive:

        def add(name, value):
            key = "DollFight/" + str(name).replace("\\", "/")
            if key in manifest:
                raise ValueError(key)
            if isinstance(value, str):
                value = value.encode("utf-8")
            if isinstance(value, Path):
                if not value.is_file() or value.is_symlink():
                    raise ValueError(value)
                value = value.read_bytes()
            manifest[key] = hashlib.sha256(value).hexdigest()
            archive.writestr(key, value)

        def tree(base, dst, omit=()):
            if not base.is_dir():
                raise FileNotFoundError(base)
            for file in sorted(base.rglob("*")):
                rel = file.relative_to(base)
                if not file.is_file() or set(rel.parts).intersection(omit):
                    continue
                if file.suffix.lower() in {".pdb", ".log", ".pyc", ".pyo", ".pth", ".bak"}:
                    continue
                if file.name in {"direct_url.json", "_virtualenv.py", "provenance.json"}:
                    continue
                if "comtypes/gen/" in rel.as_posix() and rel.name != "__init__.py":
                    continue
                add(dst + "/" + rel.as_posix(), file)

        add("DollFight.exe", ROOT / "DollFight.exe")
        add("使用说明.txt", "\ufeff" + NOTES)
        add("Licenses/README.txt", "Place your own astra-body-license.txt here if required.\r\n")
        for script, mode in (("Offline", "Replay"), ("Practice", "SingleCamera")):
            add(
                script + ".cmd",
                '@echo off\r\nstart "" "%~dp0DollFight.exe" -dollfight' + mode + " %*\r\n",
            )

        for name in (
            "DollFight.exe",
            "DollFightHost.exe",
            "UnityPlayer.dll",
            "UnityCrashHandler64.exe",
        ):
            add("Game/" + name, player / name)
        for name in ("DollFight_Data", "MonoBleedingEdge", "D3D12"):
            tree(player / name, "Game/" + name)
        for file in (ROOT / "unity/Assets/StreamingAssets/DollFight/Interface").iterdir():
            if file.suffix in {".json", ".png"}:
                key = (
                    "DollFight/Game/DollFight_Data/StreamingAssets/DollFight/Interface/" + file.name
                )
                if manifest.get(key) != hashlib.sha256(file.read_bytes()).hexdigest():
                    raise ValueError("Rebuild launcher and refresh player artwork: " + file.name)
        for file in sorted(ASTRA.glob("*.dll")):
            if not file.name.endswith("-d-2.dll"):
                add("Runtime/Astra/" + file.name, file)
        for file in sorted((ASTRA / "Plugins").glob("*.dll")):
            add("Runtime/Astra/Plugins/" + file.name, file)
        for name in ("OpenNI.ini", "orbbec.ini", "astra.toml"):
            value = (ASTRA / name).read_bytes()
            if re.search(rb"(?i)([a-z]:[\\/]|license|password|token|secret)", value):
                raise ValueError("Local SDK settings in " + name)
            add("Runtime/Astra/" + name, value)
        for name in ("AstraUnityBridge.exe", "Inconsolata.otf"):
            add("Runtime/Astra/" + name, ASTRA / name)
        for name in (
            "body_orientation bodyfeed curls export_depth feed hand3d overlay preview protocol "
            "run skeleton tracker wrist_depth"
        ).split():
            add(f"Runtime/Tracking/{name}.py", TRACKING / (name + ".py"))
        for model in ("hand_landmarker.task", "pose_landmarker_lite.task"):
            add(f"Runtime/Tracking/models/{model}", TRACKING / "models" / model)
        for name in ("python.exe", "python3.dll", version + ".dll", "LICENSE.txt"):
            add("Runtime/Python/" + name, PY / name)
        for file in PY.glob("vcruntime*.dll"):
            add("Runtime/Python/" + file.name, file)
        skip = ("test", "tests", "__pycache__", "idlelib", "ensurepip", "turtledemo")
        tree(PY / "DLLs", "Runtime/Python/DLLs")
        tree(PY / "Lib", "Runtime/Python/Lib", skip + ("site-packages",))
        tree(SITE, "Runtime/Python/Lib/site-packages", skip)
        # Isolated path file ignores the destination machine's registry, user
        # site-packages, PYTHONHOME and PYTHONPATH. No venv launchers or pyvenv.cfg.
        add(
            "Runtime/Python/" + version + "._pth",
            ".\nDLLs\nLib\nLib/site-packages\n../Tracking\nimport site\n",
        )
        add("SHA256SUMS", "".join(f"{v}  {k[10:]}\n" for k, v in sorted(manifest.items())))
    if target.exists():
        raise FileExistsError(target)
    stage.rename(target)
    print(target, len(manifest), "files", target.stat().st_size, "bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--player",
        type=Path,
        default=ROOT / "Game" if (ROOT / "Game").is_dir() else ROOT / "outputs/arcade-select",
    )
    parser.add_argument("--output", type=Path, required=True)
    config = parser.parse_args()
    build(config.player.resolve(), config.output.resolve())
