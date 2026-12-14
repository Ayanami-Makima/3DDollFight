@echo off
setlocal
cd /d "%~dp0"
set "player=outputs\arcade-select\DollFight.exe"
if exist "Game\DollFight.exe" set "player=Game\DollFight.exe"
if not exist "%player%" (
    echo No local Unity build yet. Open Start-Unity.cmd and build with:
    echo DollFight - Build Windows Demo
    pause
    exit /b 1
)
if exist "DollFight.exe" (
    start "" "DollFight.exe" %*
) else (
    start "" "%player%" -dollfightDualCamera -force-d3d11 -screen-fullscreen 1 -window-mode borderless %*
)
