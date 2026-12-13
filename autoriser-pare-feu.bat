@echo off
setlocal
cd /d "%~dp0"
echo ============================================================
echo   IP MASTER - ouverture des ports dans le pare-feu Windows
echo   HTTP : 5080   ^|   TCP : 9000
echo ============================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\autoriser-pare-feu.ps1"
endlocal
