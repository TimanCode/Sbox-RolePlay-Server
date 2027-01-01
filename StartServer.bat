@echo off
setlocal
cd /d "%~dp0"
if not defined FACEPUNCH_ENGINE set "FACEPUNCH_ENGINE=%ProgramFiles(x86)%\Steam\steamapps\common\sbox"
set "PY=%LOCALAPPDATA%\RoleplayLocal\venv\Scripts\python.exe"
if not exist "%PY%" python -m venv "%LOCALAPPDATA%\RoleplayLocal\venv"
"%PY%" -c "import psycopg" 2>nul || "%PY%" -m pip install "psycopg[binary]==3.3.2"
if errorlevel 1 goto failed
"%PY%" -u tools\local\server.py %*
if not errorlevel 1 exit /b 0
:failed
echo Local server failed. Check the message above.
pause
exit /b 1
