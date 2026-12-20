@echo off
rem Stop Paperclip Tooba — one click. Closes admission, drains owned work, keeps the queue.
setlocal
set "SCRIPT_DIR=%~dp0"
set "LAUNCH=%SCRIPT_DIR%tooba-orch.launch.mjs"
if not exist "%LAUNCH%" set "LAUNCH=%~dp0scripts\orchestration\tooba-orch.launch.mjs"
if not exist "%LAUNCH%" (
  echo [STOP] launcher not found next to this file. Recreate the desktop shortcut from
  echo        scripts\orchestration\Stop Paperclip Tooba.cmd in the worktree.
  pause
  exit /b 3
)
where node >nul 2>nul
if errorlevel 1 (
  echo [STOP] Node.js not found on PATH.
  pause
  exit /b 3
)
node "%LAUNCH%" stop
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
  echo.
  echo [STOP] owned work is still draining ^(exit %RC%^). Click Stop again to see the final state.
  pause
)
exit /b %RC%
