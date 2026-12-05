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

Write-Host ""
Write-Host "Tamamlandi! Hazir ciktilar:" -ForegroundColor Cyan
Write-Host "  - publish\server\RafDefteri.Server.exe  (veya: dotnet publish\server\RafDefteri.Server.dll)"
Write-Host "  - publish\web\RafDefteri.Web.exe        (veya: dotnet publish\web\RafDefteri.Web.dll)"
Write-Host "  - publish\testgui\RafDefteri.TestGui.exe"
