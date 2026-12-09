@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0"
start "Backend local" cmd /k call "%~dp0start-backend.cmd"
start "Frontend local" cmd /k call "%~dp0start-frontend.cmd"
