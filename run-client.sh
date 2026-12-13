#!/usr/bin/env bash
set -e
cd "$(dirname "$0")"

HOST="${1:-127.0.0.1}"
PORT="${2:-9000}"

dotnet run --project src/IPMaster.Client -- "$HOST" "$PORT"
