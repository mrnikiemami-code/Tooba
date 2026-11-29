@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0switch-edition.ps1" -Edition SingleStore
if errorlevel 1 pause
