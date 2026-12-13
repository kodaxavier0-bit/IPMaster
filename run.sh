#!/usr/bin/env bash
set -e
cd "$(dirname "$0")"

echo "============================================================"
echo "  IP MASTER - serveur C#"
echo "  HTTP : 5080   |   TCP : 9000"
echo "============================================================"
echo "Adresses IPv4 locales :"
hostname -I 2>/dev/null || true
echo
echo "Interface web : http://localhost:5080"
echo "Depuis un autre poste : http://ADRESSE_IP:5080"
echo

dotnet run --project src/IPMaster.Web
