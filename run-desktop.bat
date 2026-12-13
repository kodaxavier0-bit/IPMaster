@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   IP MASTER - Application de bureau (WPF) + serveur C#
echo   HTTP/API : 5080   ^|   TCP : 9000
echo ============================================================
echo.

if not exist "src\IPMaster.Desktop\bin\Debug\net8.0-windows\IPMaster.Desktop.exe" (
    echo Compilation de la solution...
    dotnet build IPMaster.sln -v minimal --nologo
    if errorlevel 1 (
        echo Echec de la compilation.
        pause
        exit /b 1
    )
)

echo Demarrage du serveur dans une fenetre separee...
start "IP MASTER - Serveur" cmd /k "cd /d ""%~dp0src\IPMaster.Web"" && dotnet bin\Debug\net8.0\IPMaster.Web.dll"

echo Attente du serveur...
timeout /t 4 >nul

echo Ouverture de l'application de bureau...
start "" "src\IPMaster.Desktop\bin\Debug\net8.0-windows\IPMaster.Desktop.exe"

endlocal
