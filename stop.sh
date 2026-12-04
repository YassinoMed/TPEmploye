#!/usr/bin/env bash
# Arrête tous les services d'EmployeeManagement (API, Blazor, Mailpit).
# Usage : ./stop.sh
set -uo pipefail

for port in 5280 5281 1025 8025; do
  pid=$(lsof -ti "tcp:${port}" 2>/dev/null || true)
  if [ -n "$pid" ]; then
    echo "→ Arrêt du port ${port} (PID ${pid})"
    kill ${pid} 2>/dev/null || true
  fi
done
pkill -f "dotnet run" 2>/dev/null || true
pkill -f "mailpit" 2>/dev/null || true
sleep 1
echo "✓ Services arrêtés"
