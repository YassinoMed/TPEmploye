#!/usr/bin/env bash
# Démarre l'environnement de développement complet d'EmployeeManagement :
#   - Mailpit   : relais SMTP local (127.0.0.1:1025) + boîte web http://localhost:8025
#   - API       : http://localhost:5280  (Swagger : http://localhost:5280/swagger)
#   - Blazor    : http://localhost:5281
# Usage : ./start.sh
set -euo pipefail

cd "$(dirname "$0")"

LOG_DIR="${TMPDIR:-/tmp}/employee-management-logs"
mkdir -p "$LOG_DIR"

free_port() {
  local port="$1"
  local pid
  pid=$(lsof -ti "tcp:${port}" 2>/dev/null || true)
  if [ -n "$pid" ]; then
    echo "→ Arrêt de l'ancien processus sur le port ${port} (PID ${pid})"
    kill ${pid} 2>/dev/null || true
    sleep 2
  fi
}

wait_for() {
  local url="$1" name="$2"
  for _ in $(seq 1 60); do
    if curl -fsS --max-time 2 "$url" -o /dev/null 2>/dev/null; then
      echo "✓ ${name} prêt : ${url}"
      return 0
    fi
    sleep 1
  done
  echo "✗ ${name} ne répond pas à ${url} — voir les logs dans ${LOG_DIR}"
  return 1
}

echo "=== Démarrage d'EmployeeManagement (logs: ${LOG_DIR}) ==="

# 1. Mailpit : capture les e-mails envoyés par SMTP en développement
free_port 1025
free_port 8025
if command -v mailpit >/dev/null 2>&1; then
  nohup mailpit --listen 127.0.0.1:8025 --smtp 127.0.0.1:1025 \
    > "${LOG_DIR}/mailpit.log" 2>&1 &
  echo "→ Mailpit lancé (PID $!)"
else
  echo "! mailpit introuvable : les e-mails resteront dans l'outbox fichier (logs/outbox)"
fi

# 2. API ASP.NET Core
free_port 5280
(cd EmployeeManagement.Api && nohup dotnet run --urls "http://localhost:5280" \
  > "${LOG_DIR}/api.log" 2>&1 &)
echo "→ API lancée"

# 3. Client Blazor WASM
free_port 5281
(cd EmployeeManagement.Web && nohup dotnet run --urls "http://localhost:5281" \
  > "${LOG_DIR}/web.log" 2>&1 &)
echo "→ Blazor lancé"

echo "=== Attente de la disponibilité des services ==="
wait_for "http://localhost:5280/health/ready" "API"
wait_for "http://localhost:5281/" "Blazor"
wait_for "http://127.0.0.1:8025/api/v1/messages" "Mailpit"

echo
echo "=== Application prête ==="
echo "  Interface Blazor : http://localhost:5281  (admin / Admin123!)"
echo "  API + Swagger    : http://localhost:5280/swagger"
echo "  Boîte e-mails    : http://localhost:8025"
echo "  Logs             : ${LOG_DIR}"
echo "  Arrêt            : ./stop.sh"
