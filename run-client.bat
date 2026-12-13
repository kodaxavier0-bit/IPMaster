@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

echo ============================================================
echo   IP MASTER - Client console C#
echo ============================================================
echo.

rem Si le client a ete publie (publier-client.bat), on l'utilise :
rem aucun SDK .NET n'est alors necessaire sur ce poste.
set "CLIENT_EXE=publish\client-win-x64\IPMaster.Client.exe"
if not exist "%CLIENT_EXE%" set "CLIENT_EXE="

if not "%~1"=="" (
    if defined CLIENT_EXE (
        "%CLIENT_EXE%" %*
    ) else (
        dotnet run --project src\IPMaster.Client -- %*
    )
    goto :end
)

set "HOST=127.0.0.1"
set "PORT=9000"
set /p "HOST=Adresse IP du serveur [127.0.0.1] : "
if "!HOST!"=="" set "HOST=127.0.0.1"
set /p "PORT=Port TCP [9000] : "
if "!PORT!"=="" set "PORT=9000"

if defined CLIENT_EXE (
    "%CLIENT_EXE%" !HOST! !PORT!
) else (
    dotnet run --project src\IPMaster.Client -- !HOST! !PORT!
)

:end
echo.
pause
endlocal
