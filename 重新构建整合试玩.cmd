@echo off
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0browser\start-integrated.ps1" -Rebuild
if errorlevel 1 pause
