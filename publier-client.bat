@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   IP MASTER - publication du client C# autonome (win-x64)
echo ============================================================
echo.
echo Le dossier publish\client-win-x64 pourra etre copie sur un autre PC
echo Windows sans installer .NET.
echo.

dotnet publish src\IPMaster.Client -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o publish\client-win-x64

if errorlevel 1 (
    echo.
    echo La publication a echoue.
    pause
    exit /b 1
)

echo.
echo Client publie : publish\client-win-x64\IPMaster.Client.exe
echo Exemple depuis un autre PC :
echo    IPMaster.Client.exe 192.168.1.25 9000
echo.
pause
endlocal
