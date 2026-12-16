@echo off
setlocal
title Cloud Router Dashboard
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\start.ps1" -OpenUi
if errorlevel 1 (
    echo.
    echo Cloud Router GUI encountered an error.
    pause
)
endlocal
