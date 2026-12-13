@echo off
setlocal
cd /d "%~dp0"

echo ============================================================
echo   IP MASTER - Demarrage du serveur C#
echo   HTTP : 5080   ^|   TCP : 9000
echo ============================================================
echo.
echo Adresses IPv4 de cette machine :
powershell -NoProfile -Command "Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | Select-Object -ExpandProperty IPAddress" 2>nul
echo.
echo Depuis un autre poste ou un telephone, ouvrez :
echo    http://ADRESSE_IP:5080
echo.
echo Client console C# depuis un autre PC :
echo    run-client.bat ADRESSE_IP 9000
echo.
echo Si le pare-feu bloque, executez PowerShell en administrateur :
echo    New-NetFirewallRule -DisplayName "IP MASTER" -Direction Inbound -LocalPort 5080,9000 -Protocol TCP -Action Allow
echo.
echo Ouverture du navigateur dans 4 secondes...
start "" cmd /c "timeout /t 4 >nul & start http://localhost:5080"
echo.
dotnet run --project src\IPMaster.Web
endlocal
