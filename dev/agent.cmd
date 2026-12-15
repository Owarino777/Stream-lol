@echo off
setlocal DisableDelayedExpansion
pushd "%~dp0.." || exit /b 1
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "DOTNET_CLI_HOME=%~dp0..\.tools\cli-home"
set "DOTNET_EXE=%~dp0..\.tools\dotnet\dotnet.exe"
if not exist "%DOTNET_EXE%" set "DOTNET_EXE=dotnet"
"%DOTNET_EXE%" run --project "src\LoLWatch.Agent\LoLWatch.Agent.csproj" --configuration Release --property:UseAppHost=false -- %*
set "AGENT_EXIT_CODE=%ERRORLEVEL%"
popd
exit /b %AGENT_EXIT_CODE%
