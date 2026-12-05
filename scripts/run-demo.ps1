param(
    [string]$BindHost = "127.0.0.1",
    [int]$ApiPort = 5180,
    [int]$WebPort = 5181,
    [switch]$Reset,
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$DemoDataDir = Join-Path $RepoRoot "demo-data\server"
$WebStateDir = Join-Path $RepoRoot "demo-data\web-state"

if ($Reset) {
    if (Test-Path (Join-Path $RepoRoot "demo-data")) {
        Remove-Item -Recurse -Force (Join-Path $RepoRoot "demo-data")
    }
    Write-Host "[Raf Defteri] Demo veritabani sifirlandi." -ForegroundColor Yellow
}

if (-not $NoBuild) {
    Write-Host "[Raf Defteri] Cozum derleniyor..." -ForegroundColor Cyan
    & dotnet build (Join-Path $RepoRoot "RafDefteri.sln") --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$serverArgs = @(
    "run", "--no-build", "--project", (Join-Path $RepoRoot "src\RafDefteri.Server"), "--no-launch-profile", "--",
    "--Server:Host=$BindHost",
    "--Server:Port=$ApiPort",
    "--Server:Environment=Testing",
    "--Server:InstanceName=sunum-demo",
    "--Storage:DataDir=$DemoDataDir",
    "--Bootstrap:SeedDemoData=true",
    "--Testing:AllowClockOverride=true"
)

$webArgs = @(
    "run", "--no-build", "--project", (Join-Path $RepoRoot "src\RafDefteri.Web"), "--no-launch-profile", "--",
    "--urls", "http://${BindHost}:${WebPort}",
    "--Api:Host=127.0.0.1",
    "--Api:Port=$ApiPort",
    "--Web:StateDir=$WebStateDir"
)

Write-Host "[Raf Defteri] API sunucusu baslatiliyor (http://${BindHost}:${ApiPort})..." -ForegroundColor Green
$serverProc = Start-Process -FilePath "dotnet" -ArgumentList $serverArgs -NoNewWindow -PassThru
Start-Sleep -Seconds 2

Write-Host "[Raf Defteri] Web istemcisi baslatiliyor (http://${BindHost}:${WebPort})..." -ForegroundColor Green
$webProc = Start-Process -FilePath "dotnet" -ArgumentList $webArgs -NoNewWindow -PassThru

Write-Host ""
Write-Host "=========================================================" -ForegroundColor Cyan
Write-Host " Raf Defteri Demo Hazir!" -ForegroundColor Cyan
Write-Host " Web     : http://127.0.0.1:${WebPort}"
Write-Host " API     : http://127.0.0.1:${ApiPort}  (OpenAPI: /openapi/v1.json)"
Write-Host " Hesaplar: admin / Admin123! | gorevli / Gorevli123! | uye1 / Uye123!"
Write-Host " Durdurmak icin Ctrl+C basin."
Write-Host "=========================================================" -ForegroundColor Cyan

try {
    while (-not $serverProc.HasExited -and -not $webProc.HasExited) {
        Start-Sleep -Milliseconds 500
    }
}
finally {
    Write-Host "`n[Raf Defteri] Sunucular kapatiliyor..." -ForegroundColor Yellow
    foreach ($p in @($webProc, $serverProc)) {
        if ($p -and -not $p.HasExited) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
    }
}
