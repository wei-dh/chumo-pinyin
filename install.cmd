@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0tools\Windows.ps1"
set "result=%errorlevel%"
pause
exit /b %result%
