# ==========================================================================
# IP MASTER - test de bout en bout : serveur HTTP + serveur TCP + client C#
# Lance le serveur, attend l'API, execute le client en mode --selftest, arrete.
# ==========================================================================
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$httpPort = 5080
$tcpPort = 9000
$server = $null
$exitCode = 1

function Write-Step($text) {
    Write-Host ""
    Write-Host "==> $text" -ForegroundColor Cyan
}

try {
    Write-Step "Compilation de la solution"
    & dotnet build IPMaster.sln -v quiet --nologo
    if ($LASTEXITCODE -ne 0) { throw "La compilation a echoue." }

    Write-Step "Demarrage du serveur (ports HTTP $httpPort / TCP $tcpPort)"
    $server = Start-Process -FilePath "dotnet" `
        -ArgumentList @("run", "--project", "src\IPMaster.Web", "--no-build", "--no-launch-profile") `
        -WorkingDirectory $root -PassThru -WindowStyle Hidden

    Write-Step "Attente de l'API REST"
    $ready = $false
    for ($i = 0; $i -lt 40; $i++) {
        try {
            $ping = Invoke-RestMethod -Uri "http://127.0.0.1:$httpPort/api/ping" -TimeoutSec 2
            if ($ping.ok) { $ready = $true; break }
        } catch {
            Start-Sleep -Milliseconds 500
        }
    }
    if (-not $ready) { throw "Le serveur HTTP n'a pas repondu sur le port $httpPort." }
    Write-Host "    API REST : OK ($($ping.message))" -ForegroundColor Green

    Write-Step "Test de l'API de calcul IPv4"
    $calc = Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$httpPort/api/calc" `
        -ContentType "application/json" -Body '{"ip":"192.168.1.0","prefix":24}'
    if ($calc.network -ne "192.168.1.0" -or $calc.usableHosts -ne 254) {
        throw "Resultat de calcul inattendu : $($calc | ConvertTo-Json -Compress)"
    }
    Write-Host "    CALC : 192.168.1.0/24 -> $($calc.network) / $($calc.usableHosts) hotes" -ForegroundColor Green

    Write-Step "Test du client TCP C# (--selftest)"
    & dotnet run --project src\IPMaster.Client --no-build -- --selftest 127.0.0.1 $tcpPort
    if ($LASTEXITCODE -ne 0) { throw "Le client TCP a signale une erreur (code $LASTEXITCODE)." }

    # ------------------------------------------------------------------
    # Verification via l'adresse LAN : c'est le chemin utilise par un
    # telephone ou un second PC. Un echec ici indique generalement le pare-feu.
    # ------------------------------------------------------------------
    try {
        $info = Invoke-RestMethod -Uri "http://127.0.0.1:$httpPort/api/info" -TimeoutSec 3
        $lan = @($info.localAddresses) | Select-Object -First 1
        if ($lan -and $lan -ne "127.0.0.1") {
            Write-Step "Test via l'adresse LAN $lan (simulation d'un autre poste)"

            $lanPing = Invoke-RestMethod -Uri "http://${lan}:$httpPort/api/ping" -TimeoutSec 4
            if (-not $lanPing.ok) { throw "L'API ne repond pas via $lan." }
            Write-Host "    API REST via LAN : OK" -ForegroundColor Green

            & dotnet run --project src\IPMaster.Client --no-build -- --selftest $lan $tcpPort
            if ($LASTEXITCODE -ne 0) {
                Write-Host "    Avertissement : le port TCP $tcpPort n'est pas joignable via $lan." -ForegroundColor Yellow
                Write-Host "    Lancez autoriser-pare-feu.bat en administrateur si un autre poste doit s'y connecter." -ForegroundColor Yellow
            } else {
                Write-Host "    Client TCP via LAN : OK" -ForegroundColor Green
            }

            $cors = Invoke-WebRequest -Uri "http://${lan}:$httpPort/api/ping" `
                -Headers @{ Origin = "http://192.168.1.50:$httpPort" } -TimeoutSec 4
            if ($cors.Headers["Access-Control-Allow-Origin"] -eq "*") {
                Write-Host "    CORS mobile : OK" -ForegroundColor Green
            } else {
                Write-Host "    Avertissement : en-tete CORS absent." -ForegroundColor Yellow
            }
        }
    }
    catch {
        Write-Host "    Avertissement : test LAN non concluant ($($_.Exception.Message))." -ForegroundColor Yellow
        Write-Host "    Verifiez le pare-feu avec autoriser-pare-feu.bat." -ForegroundColor Yellow
    }

    $exitCode = 0
    Write-Host ""
    Write-Host "SUCCES : serveur, API REST et client TCP communiquent correctement." -ForegroundColor Green
}
catch {
    Write-Host ""
    Write-Host "ECHEC : $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = 1
}
finally {
    if ($server -and -not $server.HasExited) {
        Write-Step "Arret du serveur de test"
        # On ignore les erreurs eventuelles de taskkill (processus deja termine).
        $previous = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        & taskkill /PID $server.Id /T /F 2>&1 | Out-Null
        Start-Sleep -Milliseconds 800
        Get-Process -Id $server.Id -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        $ErrorActionPreference = $previous
    }
}

exit $exitCode
