@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   IP MASTER - tests unitaires (calculs, planification, equipements)
echo ============================================================
echo.

dotnet test tests\IPMaster.Tests --nologo --logger "console;verbosity=normal"
set "CODE=%ERRORLEVEL%"

echo.
if "%CODE%"=="0" (
    echo Tests unitaires : OK
) else (
    echo Tests unitaires : ECHEC ^(code %CODE%^)
)
echo.
echo Pour le test client-serveur complet, lancez : test-reseau.bat
exit /b %CODE%
