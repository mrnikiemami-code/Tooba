@echo off
rem Paperclip Tooba status — read-only, no model calls. Same script as the two launchers.
setlocal
set "SCRIPT_DIR=%~dp0"
set "LAUNCH=%SCRIPT_DIR%tooba-orch.launch.mjs"
if not exist "%LAUNCH%" set "LAUNCH=%~dp0scripts\orchestration\tooba-orch.launch.mjs"
where node >nul 2>nul
if errorlevel 1 (
  echo [STATUS] Node.js not found on PATH.
  pause
  exit /b 3
)
if /I "%~1"=="cost" ( node "%LAUNCH%" cost ) else ( node "%LAUNCH%" status )
if "%~1"=="" pause
exit /b %ERRORLEVEL%
