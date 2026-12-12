@echo off
setlocal
cd /d "%~dp0"
if not exist "outputs\arcade-select\DollFight.exe" (
    echo No local Unity build yet. Open Start-Unity.cmd and build with:
    echo DollFight - Build Windows Demo
    pause
    exit /b 1
)
if exist "DollFight.exe" (
    start "" "DollFight.exe" %*
) else (
    start "" "outputs\arcade-select\DollFight.exe" -dollfightDualCamera -force-d3d12 -screen-fullscreen 1 -window-mode borderless %*
)
