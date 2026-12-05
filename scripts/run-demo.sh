#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT

set -euo pipefail

BIND_HOST="${BIND_HOST:-127.0.0.1}"
API_PORT="${API_PORT:-5180}"
WEB_PORT="${WEB_PORT:-5181}"
RESET_DB=0
NO_BUILD=0

for arg in "$@"; do
  case "$arg" in
    --reset) RESET_DB=1 ;;
    --no-build) NO_BUILD=1 ;;
    --lan) BIND_HOST="0.0.0.0" ;;
  esac
done

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
DEMO_DIR="$REPO_ROOT/demo-data"
SERVER_DATA="$DEMO_DIR/server"
WEB_STATE="$DEMO_DIR/web-state"

if [[ "$RESET_DB" -eq 1 ]]; then
  rm -rf "$DEMO_DIR"
  echo "[Raf Defteri] Demo veritabani sifirlandi."
fi

if [[ "$NO_BUILD" -eq 0 ]]; then
  echo "[Raf Defteri] Cozum derleniyor..."
  dotnet build "$REPO_ROOT/RafDefteri.sln" --nologo
fi

SERVER_PID=""
WEB_PID=""

cleanup() {
  echo ""
  echo "[Raf Defteri] Sunucular kapatiliyor..."
  [[ -n "$WEB_PID" ]] && kill "$WEB_PID" 2>/dev/null || true
  [[ -n "$SERVER_PID" ]] && kill "$SERVER_PID" 2>/dev/null || true
  wait 2>/dev/null || true
}
trap cleanup INT TERM EXIT

echo "[Raf Defteri] API sunucusu baslatiliyor (http://${BIND_HOST}:${API_PORT})..."
dotnet run --no-build --project "$REPO_ROOT/src/RafDefteri.Server" --no-launch-profile -- \
  --Server:Host="$BIND_HOST" \
  --Server:Port="$API_PORT" \
  --Server:Environment=Development \
  --Server:InstanceName=sunum-demo \
  --Storage:DataDir="$SERVER_DATA" \
  --Bootstrap:SeedDemoData=true &
SERVER_PID=$!

sleep 2

echo "[Raf Defteri] Web istemcisi baslatiliyor (http://${BIND_HOST}:${WEB_PORT})..."
dotnet run --no-build --project "$REPO_ROOT/src/RafDefteri.Web" --no-launch-profile -- \
  --urls "http://${BIND_HOST}:${WEB_PORT}" \
  --Api:Host=127.0.0.1 \
  --Api:Port="$API_PORT" \
  --Web:StateDir="$WEB_STATE" &
WEB_PID=$!

echo ""
echo "========================================================="
echo " Raf Defteri Demo Hazir!"
echo " Web     : http://127.0.0.1:${WEB_PORT}"
echo " API     : http://127.0.0.1:${API_PORT}  (OpenAPI: /openapi/v1.json)"
echo " Hesaplar: admin / Admin123! | gorevli / Gorevli123! | uye1 / Uye123!"
echo " Durdurmak icin Ctrl+C basin."
echo "========================================================="

wait -n "$SERVER_PID" "$WEB_PID"
