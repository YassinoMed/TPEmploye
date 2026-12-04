#!/bin/sh
# Rewrites the Blazor configuration so the browser knows which API to call and,
# optionally, which demonstration account is displayed on the login page.
# The variables are provided by docker-compose.
set -eu

CONFIG_FILE=/usr/share/nginx/html/appsettings.json
API_BASE_URL="${API_BASE_URL:-http://localhost:5280/}"
DEMO_CREDENTIALS_ENABLED="${DEMO_CREDENTIALS_ENABLED:-false}"
DEMO_CREDENTIALS_USERNAME="${DEMO_CREDENTIALS_USERNAME:-}"
DEMO_CREDENTIALS_PASSWORD="${DEMO_CREDENTIALS_PASSWORD:-}"

if [ -f "$CONFIG_FILE" ]; then
    if [ "$DEMO_CREDENTIALS_ENABLED" = "true" ]; then
        printf '{\n  "ApiBaseUrl": "%s",\n  "DemoCredentials": {\n    "Enabled": true,\n    "Username": "%s",\n    "Password": "%s"\n  }\n}\n' \
            "$API_BASE_URL" "$DEMO_CREDENTIALS_USERNAME" "$DEMO_CREDENTIALS_PASSWORD" > "$CONFIG_FILE"
    else
        printf '{\n  "ApiBaseUrl": "%s",\n  "DemoCredentials": {\n    "Enabled": false,\n    "Username": "",\n    "Password": ""\n  }\n}\n' \
            "$API_BASE_URL" > "$CONFIG_FILE"
    fi
fi
