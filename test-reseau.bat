@echo off
setlocal
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\test-reseau.ps1"
set "CODE=%ERRORLEVEL%"
echo.
if "%CODE%"=="0" (
    echo Test reseau termine : OK
) else (
    echo Test reseau termine avec erreur ^(code %CODE%^).
)
pause
exit /b %CODE%
