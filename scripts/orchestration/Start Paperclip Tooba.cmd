@echo off
rem Start Paperclip Tooba — one click. One durable supervisor, idle costs no model calls.
rem The launcher resolves its own folder, so the worktree can move without editing source.
setlocal
set "SCRIPT_DIR=%~dp0"
set "LAUNCH=%SCRIPT_DIR%tooba-orch.launch.mjs"
if not exist "%LAUNCH%" set "LAUNCH=%~dp0scripts\orchestration\tooba-orch.launch.mjs"
if not exist "%LAUNCH%" (
  echo [START] launcher not found next to this file. Recreate the desktop shortcut from
  echo         scripts\orchestration\Start Paperclip Tooba.cmd in the worktree.
  pause
  exit /b 3
)
where node >nul 2>nul
if errorlevel 1 (
  echo [START] Node.js not found on PATH.
  pause
  exit /b 3
)
node "%LAUNCH%" start
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
  echo.
  echo [START] did not complete cleanly ^(exit %RC%^). See the report above.
  pause
)
exit /b %RC%
