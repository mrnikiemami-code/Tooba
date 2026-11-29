@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0switch-edition.ps1" -Edition Marketplace
if errorlevel 1 pause
