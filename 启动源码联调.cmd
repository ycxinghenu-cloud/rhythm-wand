@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0browser\start.ps1" -NoLaunch
if errorlevel 1 pause
