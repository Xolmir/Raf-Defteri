#!/usr/bin/env bash
set -euo pipefail

CONFIGURATION="${1:-Release}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
PUBLISH_ROOT="$REPO_ROOT/publish"

echo "[1/5] Cozum derleniyor ($CONFIGURATION)..."
dotnet build "$REPO_ROOT/RafDefteri.sln" -c "$CONFIGURATION" --nologo

echo "[2/5] Otomatik testler calistiriliyor..."
dotnet test "$REPO_ROOT/RafDefteri.sln" -c "$CONFIGURATION" --no-build --nologo

echo "[3/5] RafDefteri.Server yayimlaniyor -> publish/server"
dotnet publish "$REPO_ROOT/src/RafDefteri.Server/RafDefteri.Server.csproj" -c "$CONFIGURATION" --no-self-contained -o "$PUBLISH_ROOT/server" --nologo

echo "[4/5] RafDefteri.Web yayimlaniyor -> publish/web"
dotnet publish "$REPO_ROOT/src/RafDefteri.Web/RafDefteri.Web.csproj" -c "$CONFIGURATION" --no-self-contained -o "$PUBLISH_ROOT/web" --nologo

echo "[5/5] RafDefteri.TestGui yayimlaniyor -> publish/testgui"
dotnet publish "$REPO_ROOT/src/RafDefteri.TestGui/RafDefteri.TestGui.csproj" -c "$CONFIGURATION" --no-self-contained -o "$PUBLISH_ROOT/testgui" --nologo

echo ""
echo "Tamamlandi! Hazir ciktilar:"
echo "  - dotnet publish/server/RafDefteri.Server.dll"
echo "  - dotnet publish/web/RafDefteri.Web.dll"
echo "  - dotnet publish/testgui/RafDefteri.TestGui.dll"
