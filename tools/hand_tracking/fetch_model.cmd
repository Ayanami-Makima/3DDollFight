@echo off
setlocal
cd /d "%~dp0"
git lfs pull --include="tools/hand_tracking/models/*.task" --exclude=""
if errorlevel 1 exit /b 1
for %%M in (models\hand_landmarker.task models\pose_landmarker_lite.task) do (
  if not exist "%%M" exit /b 1
  if %%~zM LSS 1024 exit /b 1
)
echo Tracking models ready.
