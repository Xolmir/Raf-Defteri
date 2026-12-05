#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT

set -euo pipefail

BIND_HOST="${BIND_HOST:-127.0.0.1}"
API_PORT="${API_PORT:-5180}"
WEB_PORT="${WEB_PORT:-5181}"
RESET_DB=0

for arg in "$@"; do
  case "$arg" in
    --reset) RESET_DB=1 ;;
    --lan) BIND_HOST="0.0.0.0" ;;
  esac
done

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DATA_ROOT="$ROOT/demo-data"

if [[ "$RESET_DB" -eq 1 ]]; then
  rm -rf "$DATA_ROOT"
fi

SERVER_PID=""
WEB_PID=""
cleanup() {
  [[ -n "$WEB_PID" ]] && kill "$WEB_PID" 2>/dev/null || true
  [[ -n "$SERVER_PID" ]] && kill "$SERVER_PID" 2>/dev/null || true
  wait 2>/dev/null || true
}
trap cleanup INT TERM EXIT

dotnet "$ROOT/server/RafDefteri.Server.dll" \
  --Server:Host="$BIND_HOST" \
  --Server:Port="$API_PORT" \
  --Server:Environment=Development \
  --Server:InstanceName=portable-demo \
  --Storage:DataDir="$DATA_ROOT/server" \
  --Bootstrap:SeedDemoData=true &
SERVER_PID=$!

sleep 2

dotnet "$ROOT/web/RafDefteri.Web.dll" \
  --urls "http://${BIND_HOST}:${WEB_PORT}" \
  --Api:Host=127.0.0.1 \
  --Api:Port="$API_PORT" \
  --Web:StateDir="$DATA_ROOT/web-state" &
WEB_PID=$!

echo "========================================================="
echo " Raf Defteri (Tasinabilir Surum) Calisiyor!"
echo " Web     : http://127.0.0.1:${WEB_PORT}"
echo " API     : http://127.0.0.1:${API_PORT}"
echo " Hesaplar: admin / Admin123! | gorevli / Gorevli123! | uye1 / Uye123!"
echo " Durdurmak icin Ctrl+C basin."
echo "========================================================="

wait -n "$SERVER_PID" "$WEB_PID"
