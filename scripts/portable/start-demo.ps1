param(
    [string]$BindHost = "127.0.0.1",
    [int]$ApiPort = 5180,
    [int]$WebPort = 5181,
    [switch]$Reset
)

$ErrorActionPreference = "Stop"
$Root = $PSScriptRoot
$DataRoot = Join-Path $Root "demo-data"
$ServerDll = Join-Path $Root "server\RafDefteri.Server.dll"
$WebDll = Join-Path $Root "web\RafDefteri.Web.dll"

if (-not (Test-Path $ServerDll) -or -not (Test-Path $WebDll)) {
    Write-Error "server\RafDefteri.Server.dll veya web\RafDefteri.Web.dll bulunamadi."
    exit 1
}

if ($Reset -and (Test-Path $DataRoot)) {
    Remove-Item -Recurse -Force $DataRoot
}

$serverArgs = @(
    $ServerDll,
    "--Server:Host=$BindHost",
    "--Server:Port=$ApiPort",
    "--Server:Environment=Testing",
    "--Server:InstanceName=portable-demo",
    "--Storage:DataDir=$(Join-Path $DataRoot 'server')",
    "--Bootstrap:SeedDemoData=true",
    "--Testing:AllowClockOverride=true"
)
$webArgs = @(
    $WebDll,
    "--urls", "http://${BindHost}:${WebPort}",
    "--Api:Host=127.0.0.1",
    "--Api:Port=$ApiPort",
    "--Web:StateDir=$(Join-Path $DataRoot 'web-state')"
)

$serverProc = Start-Process -FilePath "dotnet" -ArgumentList $serverArgs -NoNewWindow -PassThru
Start-Sleep -Seconds 2
$webProc = Start-Process -FilePath "dotnet" -ArgumentList $webArgs -NoNewWindow -PassThru

Write-Host "=========================================================" -ForegroundColor Cyan
Write-Host " Raf Defteri (Tasinabilir Surum) Calisiyor!" -ForegroundColor Cyan
Write-Host " Web     : http://127.0.0.1:${WebPort}"
Write-Host " API     : http://127.0.0.1:${ApiPort}"
Write-Host " Hesaplar: admin / Admin123! | gorevli / Gorevli123! | uye1 / Uye123!"
Write-Host " Durdurmak icin Ctrl+C basin."
Write-Host "=========================================================" -ForegroundColor Cyan

try {
    while (-not $serverProc.HasExited -and -not $webProc.HasExited) {
        Start-Sleep -Milliseconds 500
    }
}
finally {
    foreach ($p in @($webProc, $serverProc)) {
        if ($p -and -not $p.HasExited) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
    }
}
