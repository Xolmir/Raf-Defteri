# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT

param(
    [string]$BindHost = "127.0.0.1",
    [int]$ApiPort = 5180,
    [int]$WebPort = 5181,
    [switch]$Reset,
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"

function Wait-DemoEndpoint($Process, [string]$Url) {
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        if ($Process.HasExited) {
            throw "Demo islemi kapandi (cikis kodu: $($Process.ExitCode)). URL: $Url"
        }

        try {
            $null = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 2
            if (-not $Process.HasExited) { return }
        }
        catch {
            $probeError = $_.Exception.Message
        }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $deadline)

    throw "Demo islemi zamaninda yanit vermedi. URL: $Url. $probeError"
}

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
    & dotnet build (Join-Path $RepoRoot "RafDefteri.sln") -c Debug --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$ServerDir = Join-Path $RepoRoot "src\RafDefteri.Server"
$WebDir = Join-Path $RepoRoot "src\RafDefteri.Web"
$ServerDll = Join-Path $ServerDir "bin\Debug\net10.0\RafDefteri.Server.dll"
$WebDll = Join-Path $WebDir "bin\Debug\net10.0\RafDefteri.Web.dll"

if (-not (Test-Path -LiteralPath $ServerDll -PathType Leaf) -or
    -not (Test-Path -LiteralPath $WebDll -PathType Leaf)) {
    throw "Demo ciktilari bulunamadi. Betigi -NoBuild olmadan calistirin."
}

$serverArgs = @(
    ('"{0}"' -f $ServerDll),
    "--Server:Host=$BindHost",
    "--Server:Port=$ApiPort",
    "--Server:Environment=Development",
    "--Server:InstanceName=sunum-demo",
    ('"--Storage:DataDir={0}"' -f $DemoDataDir),
    "--Bootstrap:SeedDemoData=true"
)

$webArgs = @(
    ('"{0}"' -f $WebDll),
    "--urls", "http://${BindHost}:${WebPort}",
    "--Api:Host=127.0.0.1",
    "--Api:Port=$ApiPort",
    ('"--Web:StateDir={0}"' -f $WebStateDir)
)

$probeHost = if ($BindHost -in "0.0.0.0", "*", "+") { "127.0.0.1" } else { $BindHost }
$serverProc = $null
$webProc = $null

try {
    Write-Host "[Raf Defteri] API sunucusu baslatiliyor (http://${BindHost}:${ApiPort})..." -ForegroundColor Green
    $serverProc = Start-Process -FilePath "dotnet" -ArgumentList $serverArgs -WorkingDirectory $ServerDir -NoNewWindow -PassThru
    Wait-DemoEndpoint $serverProc "http://${probeHost}:${ApiPort}/api/v1/health"

    Write-Host "[Raf Defteri] Web istemcisi baslatiliyor (http://${BindHost}:${WebPort})..." -ForegroundColor Green
    $webProc = Start-Process -FilePath "dotnet" -ArgumentList $webArgs -WorkingDirectory $WebDir -NoNewWindow -PassThru
    Wait-DemoEndpoint $webProc "http://${probeHost}:${WebPort}/"

    Write-Host ""
    Write-Host "=========================================================" -ForegroundColor Cyan
    Write-Host " Raf Defteri Demo Hazir!" -ForegroundColor Cyan
    Write-Host " Web     : http://${probeHost}:${WebPort}"
    Write-Host " API     : http://${probeHost}:${ApiPort}  (OpenAPI: /openapi/v1.json)"
    Write-Host " Hesaplar: admin / Admin123! | gorevli / Gorevli123! | uye1 / Uye123!"
    Write-Host " Durdurmak icin Ctrl+C basin."
    Write-Host "=========================================================" -ForegroundColor Cyan

    while (-not $serverProc.HasExited -and -not $webProc.HasExited) {
        Start-Sleep -Milliseconds 500
    }

    foreach ($p in @($webProc, $serverProc)) {
        if ($p.HasExited -and $p.ExitCode -ne 0) {
            throw "Demo islemi hata ile kapandi (cikis kodu: $($p.ExitCode))."
        }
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
