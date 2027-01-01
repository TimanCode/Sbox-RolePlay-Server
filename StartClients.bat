@echo off
setlocal
if not defined FACEPUNCH_ENGINE set "FACEPUNCH_ENGINE=%ProgramFiles(x86)%\Steam\steamapps\common\sbox"
cd /d "%FACEPUNCH_ENGINE%" || exit /b 1
if not exist sbox.exe exit /b 1
tasklist /FI "IMAGENAME eq sbox-server.exe" | find /I "sbox-server.exe" >nul
if errorlevel 1 (
  echo Start StartServer.bat first and wait for RP PostgreSQL ready.
  pause
  exit /b 1
)
python -u "%~dp0tools\local\clients.py"
if errorlevel 1 (
  pause
  exit /b 1
)
