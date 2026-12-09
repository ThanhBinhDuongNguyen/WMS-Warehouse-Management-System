@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0frontend"
set "NEXT_PUBLIC_API_URL=/api"
set "WMS_API_ORIGIN=http://localhost:5118"
if not exist node_modules call npm ci
if errorlevel 1 exit /b 1
call npm run dev -- -p 3214
if errorlevel 1 pause
