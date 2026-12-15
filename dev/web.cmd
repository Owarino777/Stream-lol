@echo off
setlocal DisableDelayedExpansion
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\scripts\start-web.ps1" %*
exit /b %ERRORLEVEL%
