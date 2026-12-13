@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   Publication de l'application de bureau IP MASTER
echo ============================================================
echo.

dotnet publish src\IPMaster.Desktop\IPMaster.Desktop.csproj ^
    -c Release -r win-x64 --self-contained true ^
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
    -o publish\desktop-win-x64

if errorlevel 1 (
    echo Echec de la publication.
    pause
    exit /b 1
)

echo.
echo Application publiee dans : publish\desktop-win-x64
echo Le serveur doit etre demarre separement (run-serveur.bat).
pause
endlocal
