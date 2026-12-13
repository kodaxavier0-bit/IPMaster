# ==========================================================================
# IP MASTER - autorise les ports HTTP (5080) et TCP (9000) dans le pare-feu.
# Relance automatiquement le script en administrateur si necessaire.
# ==========================================================================
$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal(
    [Security.Principal.WindowsIdentity]::GetCurrent()
)
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host "Elevation necessaire : relance en administrateur..." -ForegroundColor Yellow
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    Start-Process -FilePath "powershell.exe" -ArgumentList $arguments -Verb RunAs
    exit 0
}

$ports = @(5080, 9000)

foreach ($port in $ports) {
    $name = "IP MASTER (TCP $port)"

    Get-NetFirewallRule -DisplayName $name -ErrorAction SilentlyContinue |
        Remove-NetFirewallRule -ErrorAction SilentlyContinue

    New-NetFirewallRule `
        -DisplayName $name `
        -Direction Inbound `
        -Protocol TCP `
        -LocalPort $port `
        -Action Allow `
        -Profile Any `
        -Group "IP MASTER" | Out-Null

    Write-Host "  Port TCP $port autorise (entrant)." -ForegroundColor Green
}

Write-Host ""
Write-Host "Pare-feu configure pour IP MASTER (ports 5080 et 9000)." -ForegroundColor Cyan
Write-Host "Les autres postes du meme reseau peuvent maintenant se connecter." -ForegroundColor Gray
Write-Host ""
Read-Host "Appuyez sur Entree pour fermer"
