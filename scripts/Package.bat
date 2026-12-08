@echo off
setlocal EnableExtensions
set "NO_PAUSE=0"
if /i "%~1"=="--no-pause" set "NO_PAUSE=1"

cd /d "%~dp0.."

set "POWERSHELL=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%POWERSHELL%" set "POWERSHELL=powershell"

"%POWERSHELL%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Package.ps1"
set "RC=%ERRORLEVEL%"

echo.
if not "%RC%"=="0" (
  echo [ERROR] Packaging failed with exit code %RC%.
  echo Review the messages above, fix the problem, then run Package.bat again.
) else (
  echo [OK] Packaging finished.
)

if "%NO_PAUSE%"=="0" pause
exit /b %RC%
