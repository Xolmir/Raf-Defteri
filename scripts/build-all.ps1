# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT

param(
    [string]$Configuration = "Release",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$PublishRoot = Join-Path $RepoRoot "publish"

Write-Host "[1/5] Cozum derleniyor ($Configuration)..." -ForegroundColor Cyan
& dotnet build (Join-Path $RepoRoot "RafDefteri.sln") -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    Write-Host "[2/5] Otomatik testler calistiriliyor..." -ForegroundColor Cyan
    & dotnet test (Join-Path $RepoRoot "RafDefteri.sln") -c $Configuration --no-build --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host "[3/5] RafDefteri.Server yayimlaniyor -> publish\server" -ForegroundColor Green
& dotnet publish (Join-Path $RepoRoot "src\RafDefteri.Server\RafDefteri.Server.csproj") -c $Configuration --no-self-contained -o (Join-Path $PublishRoot "server") --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[4/5] RafDefteri.Web yayimlaniyor -> publish\web" -ForegroundColor Green
& dotnet publish (Join-Path $RepoRoot "src\RafDefteri.Web\RafDefteri.Web.csproj") -c $Configuration --no-self-contained -o (Join-Path $PublishRoot "web") --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[5/5] RafDefteri.TestGui yayimlaniyor -> publish\testgui" -ForegroundColor Green
& dotnet publish (Join-Path $RepoRoot "src\RafDefteri.TestGui\RafDefteri.TestGui.csproj") -c $Configuration --no-self-contained -o (Join-Path $PublishRoot "testgui") --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $PSScriptRoot "portable\start-demo.ps1") (Join-Path $PublishRoot "start-demo.ps1") -Force
Copy-Item (Join-Path $PSScriptRoot "portable\start-demo.sh") (Join-Path $PublishRoot "start-demo.sh") -Force

Write-Host ""
Write-Host "Tamamlandi! Hazir tasinabilir klasor: publish\" -ForegroundColor Cyan
Write-Host "  - publish\start-demo.ps1  (veya Linux'ta: ./publish/start-demo.sh)"
Write-Host "  - publish\server\RafDefteri.Server.exe"
Write-Host "  - publish\web\RafDefteri.Web.exe"
Write-Host "  - publish\testgui\RafDefteri.TestGui.exe"
