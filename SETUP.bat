@echo off
setlocal
title Setup Jarvis Cloud Router Module
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\setup.ps1" %*
if errorlevel 1 (
    echo.
    echo Setup encountered an error.
    pause
    exit /b 1
)
endlocal
