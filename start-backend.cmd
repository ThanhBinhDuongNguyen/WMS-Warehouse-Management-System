@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
set "ASPNETCORE_ENVIRONMENT=Development"
set "DOTNET_ENVIRONMENT=Development"
set "DemoData__Enabled=true"
dotnet run --project "backend\NexusOms.WmsRma.Api" --no-launch-profile --urls http://localhost:5118
if errorlevel 1 pause
