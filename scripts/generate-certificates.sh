#!/bin/sh
# Generates the self-signed certificate used by the API and by the reverse
# proxy. The certificate is created once and shared through a volume.
#
# Environment variables:
#   CERT_DIR   directory where the certificate is written
#   CERT_NAME  base name of the generated files
#   CERT_CN    common name of the certificate
#   CERT_DAYS  validity in days
set -eu

CERT_DIR="${CERT_DIR:-/app/certs}"
CERT_NAME="${CERT_NAME:-employee-management}"
CERT_CN="${CERT_CN:-localhost}"
CERT_DAYS="${CERT_DAYS:-825}"

mkdir -p "$CERT_DIR"

key="$CERT_DIR/$CERT_NAME.key"
crt="$CERT_DIR/$CERT_NAME.crt"
pfx="$CERT_DIR/$CERT_NAME.pfx"

if [ -f "$key" ] && [ -f "$crt" ] && [ -f "$pfx" ]; then
    echo "The certificate '$CERT_NAME' already exists: nothing to do."
    exit 0
fi

config="$CERT_DIR/$CERT_NAME.cnf"
cat > "$config" <<EOF
[req]
distinguished_name = req_distinguished_name
x509_extensions = v3_req
prompt = no

[req_distinguished_name]
CN = $CERT_CN
O = Employee Management

[v3_req]
basicConstraints = CA:FALSE
keyUsage = digitalSignature, keyEncipherment
extendedKeyUsage = serverAuth
subjectAltName = @alt_names

[alt_names]
DNS.1 = localhost
DNS.2 = api
DNS.3 = web
IP.1 = 127.0.0.1
IP.2 = ::1
EOF

openssl req -x509 -nodes -days "$CERT_DAYS" \
    -newkey rsa:2048 \
    -keyout "$key" \
    -out "$crt" \
    -config "$config"

chmod 600 "$key"
chmod 644 "$crt"
rm -f "$config"

# Kestrel loads the certificate from a single PKCS#12 file: the PEM pair is
# only used by the reverse proxy (nginx).
openssl pkcs12 -export \
    -inkey "$key" \
    -in "$crt" \
    -out "$pfx" \
    -passout pass: \
    -name "$CERT_NAME"

chmod 600 "$pfx"

openssl x509 -in "$crt" -noout -subject -dates
echo "The certificate was generated in $CERT_DIR."
