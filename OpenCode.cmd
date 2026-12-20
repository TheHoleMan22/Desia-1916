@echo off
setlocal
cd /d "%~dp0"
set "OC=%USERPROFILE%\AppData\Local\Programs\ai.opencode.desktop\opencode-cli.exe"
if not exist "%OC%" (
 echo OpenCode Desktop CLI is missing. Open this repository in OpenCode Desktop.
 pause
 exit /b 1
)
"%OC%" "%CD%"
if errorlevel 1 pause
