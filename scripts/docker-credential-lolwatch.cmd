@echo off
setlocal DisableDelayedExpansion
rem No persistent store. A registry key is inherited only by the push process.
if "%~1"=="get" goto get
if "%~1"=="store" goto discard
if "%~1"=="erase" goto discard
if "%~1"=="list" echo {}
exit /b 0
:get
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "if ([Console]::In.ReadToEnd().Trim() -ceq $env:LOLWATCH_REGISTRY -and $env:LOLWATCH_REGISTRY_KEY) { @{Username='nologin'; Secret=$env:LOLWATCH_REGISTRY_KEY} | ConvertTo-Json -Compress } else { 'credentials not found in native keychain'; exit 1 }"
exit /b %errorlevel%
:discard
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "$null = [Console]::In.ReadToEnd()"
exit /b %errorlevel%
