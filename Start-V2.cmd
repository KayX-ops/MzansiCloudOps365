@echo off
setlocal
cd /d "%~dp0"
echo Mzansi CloudOps 365  -  Version 2
echo Keep this window open. Press Ctrl+C to stop the server.
powershell.exe -NoProfile -File ".\phase2\Start-Development.ps1" -Review
if errorlevel 1 (
 echo Startup failed. Check the message above.
 echo If Windows blocked the script, review the download instructions in V2.md.
 pause
)
