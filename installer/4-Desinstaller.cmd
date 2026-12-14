@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall-LoLWatch.ps1"
set "result=%ERRORLEVEL%"
echo Appuyez sur une touche pour fermer cette fenetre.
pause >nul
exit /b %result%
