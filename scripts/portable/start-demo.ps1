# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT

param(
    [string]$BindHost = "127.0.0.1",
    [int]$ApiPort = 5180,
    [int]$WebPort = 5181,
    [switch]$Reset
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
    ('"{0}"' -f $ServerDll),
    "--Server:Host=$BindHost",
    "--Server:Port=$ApiPort",
    "--Server:Environment=Development",
    "--Server:InstanceName=portable-demo",
    ('"--Storage:DataDir={0}"' -f (Join-Path $DataRoot 'server')),
    "--Bootstrap:SeedDemoData=true"
)
$webArgs = @(
    ('"{0}"' -f $WebDll),
    "--urls", "http://${BindHost}:${WebPort}",
    "--Api:Host=127.0.0.1",
    "--Api:Port=$ApiPort",
    ('"--Web:StateDir={0}"' -f (Join-Path $DataRoot 'web-state'))
)

$probeHost = if ($BindHost -in "0.0.0.0", "*", "+") { "127.0.0.1" } else { $BindHost }
$serverProc = $null
$webProc = $null

try {
    $serverProc = Start-Process -FilePath "dotnet" -ArgumentList $serverArgs -NoNewWindow -PassThru
    Wait-DemoEndpoint $serverProc "http://${probeHost}:${ApiPort}/api/v1/health"
    $webProc = Start-Process -FilePath "dotnet" -ArgumentList $webArgs -NoNewWindow -PassThru
    Wait-DemoEndpoint $webProc "http://${probeHost}:${WebPort}/"

    Write-Host "=========================================================" -ForegroundColor Cyan
    Write-Host " Raf Defteri (Tasinabilir Surum) Calisiyor!" -ForegroundColor Cyan
    Write-Host " Web     : http://${probeHost}:${WebPort}"
    Write-Host " API     : http://${probeHost}:${ApiPort}"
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
    foreach ($p in @($webProc, $serverProc)) {
        if ($p -and -not $p.HasExited) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        }
    }
}
