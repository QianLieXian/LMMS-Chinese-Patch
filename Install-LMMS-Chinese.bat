@echo off
setlocal
if not exist "%~dp0LMMS-Chinese-Setup.exe" (
    echo Extract the entire ZIP before running this file.
    pause
    exit /b 1
)
start "" /wait "%~dp0LMMS-Chinese-Setup.exe"
exit /b %errorlevel%
