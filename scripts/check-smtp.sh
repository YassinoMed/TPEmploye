#!/usr/bin/env bash
# End-to-end validation of the SMTP transport: the API is started with the
# MAIL_* environment variables, a user is registered and the verification
# email must be delivered through the relay.
#
#   bash scripts/check-smtp.sh [adresse-de-test]
#
# The credentials are read from the local .env (never versioned). A real
# message is sent to the address given as argument (the configured sender by
# default).
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
API_URL="http://localhost:5390"
RECIPIENT="${1:-}"
DATA_DIR="$(mktemp -d)"
LOG_FILE="$DATA_DIR/api.log"

cd "$PROJECT_ROOT"

if [ ! -f "$PROJECT_ROOT/.env" ]; then
  echo "ERREUR : le fichier .env est absent. Copiez .env.example puis complétez-le." >&2
  exit 1
fi

# Load the local .env (never versioned) and export the MAIL_* variables.
set -a
# shellcheck disable=SC1091
source "$PROJECT_ROOT/.env"
set +a

RECIPIENT="${RECIPIENT:-${MAIL_FROM_ADDRESS:-}}"
if [ -z "$RECIPIENT" ]; then
  echo "ERREUR : aucune adresse de destinataire (argument ou MAIL_FROM_ADDRESS)." >&2
  exit 1
fi

export APP_NAME="${APP_NAME:-Employee Management}"
export ConnectionStrings__DefaultConnection="Data Source=$DATA_DIR/mail-check.db"
export ASPNETCORE_ENVIRONMENT=Development

echo "→ relais      : ${MAIL_HOST}:${MAIL_PORT} (scheme=${MAIL_SCHEME}, mailer=${MAIL_MAILER})"
echo "→ expéditeur  : ${MAIL_FROM_NAME} <${MAIL_FROM_ADDRESS}>"
echo "→ destinataire: ${RECIPIENT}"

dotnet run --project EmployeeManagement.Api/EmployeeManagement.Api.csproj --urls "$API_URL" \
  > "$LOG_FILE" 2>&1 &
API_PID=$!

cleanup() {
  kill -9 "$API_PID" 2>/dev/null || true
  wait "$API_PID" 2>/dev/null || true
  echo "--- journal de l'API (fin) ---"
  tail -40 "$LOG_FILE"
  rm -rf "$DATA_DIR"
}
trap cleanup EXIT

for _ in $(seq 1 120); do
  if curl -fsS "$API_URL/health/live" >/dev/null 2>&1; then break; fi
  sleep 1
done

echo "→ inscription d'un utilisateur de contrôle"
HTTP_CODE=$(curl -s -o "$DATA_DIR/register.json" -w "%{http_code}" \
  -X POST "$API_URL/api/auth/register" \
  -H "Content-Type: application/json" \
  -d "{\"username\":\"mailcheck\",\"email\":\"${RECIPIENT}\",\"password\":\"MailCheck123!\"}")
echo "  HTTP $HTTP_CODE -> $(cat "$DATA_DIR/register.json")"

sleep 6

echo
echo "--- lignes relatives à l'e-mail dans le journal ---"
grep -iE "email|smtp|relay|outbox|verification" "$LOG_FILE" | tail -20 || echo "(aucune ligne)"

if grep -q "email was sent to" "$LOG_FILE"; then
  echo
  echo "RÉSULTAT : envoi SMTP réussi."
  exit 0
fi

echo
echo "RÉSULTAT : aucun envoi SMTP confirmé (voir le journal ci-dessus)."
exit 1
