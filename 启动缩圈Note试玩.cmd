@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0browser\preview-notes.ps1" -Phone
if errorlevel 1 pause
