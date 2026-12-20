@echo off
setlocal
cd /d "%~dp0"
set "ZED=%USERPROFILE%\AppData\Local\Programs\Zed\bin\zed.exe"
if not exist "%ZED%" (
 echo Open this folder in Zed.
 pause
 exit /b 1
)
"%ZED%" "%CD%" "%CD%\TASKS.md"
if errorlevel 1 pause
