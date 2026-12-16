@echo off
setlocal
set "MOD_ROOT=%~dp0"
if "%MOD_ROOT:~-1%"=="\" set "MOD_ROOT=%MOD_ROOT:~0,-1%"
"%MOD_ROOT%\bin\router-mcp.exe" --router-root "%MOD_ROOT%" %*
