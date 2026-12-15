@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0tools\Install.ps1"
set "result=%errorlevel%"
pause
exit /b %result%
