param(
    [int]$BuiltinPort = 11437,
    [int]$FreeLlmApiPort = 3001,
    [switch]$OpenUi,
    [switch]$BuiltinOnly
)

$ErrorActionPreference = "Stop"
[System.Net.WebRequest]::DefaultWebProxy = $null
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModRoot = (Resolve-Path "$ScriptDir\..").Path
$BinDir = Join-Path $ModRoot "bin"
$LogsDir = Join-Path $ModRoot "logs"
$CfgDir = Join-Path $ModRoot "config"
if (-not (Test-Path $LogsDir)) { New-Item -ItemType Directory -Path $LogsDir -Force | Out-Null }

# Auto-compile if missing or source changed
$CscExe = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$RouterSrc = Join-Path $ModRoot "builtin-router\CloudRouterProxy.cs"
$RouterExe = Join-Path $BinDir "cloud-router.exe"
if ((Test-Path $CscExe) -and (-not (Test-Path $RouterExe) -or ((Get-Item $RouterSrc).LastWriteTimeUtc -gt (Get-Item $RouterExe).LastWriteTimeUtc))) {
    & $CscExe /nologo /target:exe /optimize+ /out:"$RouterExe" /r:System.Web.Extensions.dll "$RouterSrc"
    if ($LASTEXITCODE -ne 0) { throw "Failed compiling cloud-router.exe" }
}
$McpSrc = Join-Path $ScriptDir "src\RouterMcpServer.cs"
$McpExe = Join-Path $BinDir "router-mcp.exe"
if ((Test-Path $CscExe) -and (-not (Test-Path $McpExe) -or ((Get-Item $McpSrc).LastWriteTimeUtc -gt (Get-Item $McpExe).LastWriteTimeUtc))) {
    & $CscExe /nologo /target:exe /optimize+ /out:"$McpExe" /r:System.Web.Extensions.dll "$McpSrc"
}

# 1. Start Built-in Cloud Router
$builtinAlive = $false
$scanPorts = @($BuiltinPort) + @(11437..11441 | Where-Object { $_ -ne $BuiltinPort -and $_ -ne 11440 })
foreach ($cand in $scanPorts) {
    try {
        $h = Invoke-RestMethod -Uri "http://127.0.0.1:$cand/health" -TimeoutSec 1 -ErrorAction Stop
        if ($h -and $h.ok -and $h.port -eq $cand) {
            $BuiltinPort = $cand
            $builtinAlive = $true
            break
        }
    } catch {}
}
$BuiltinUrl = "http://127.0.0.1:$BuiltinPort"
$RouterPidFile = Join-Path $LogsDir "cloud_router.pid"
$RouterPortFile = Join-Path $LogsDir "cloud_router.port"
if ($builtinAlive) {
    "$BuiltinPort" | Set-Content -Path $RouterPortFile -Force
}
if (-not $builtinAlive) {
    foreach ($cand in $scanPorts) {
        $inUse = Get-NetTCPConnection -LocalPort $cand -State Listen -ErrorAction SilentlyContinue
        if (-not $inUse) { $BuiltinPort = $cand; break }
    }
    $BuiltinUrl = "http://127.0.0.1:$BuiltinPort"
    $CfgPath = Join-Path $CfgDir "cloud_tiers.json"
    $MetricsPath = Join-Path $CfgDir "router_metrics.json"
    $UiPath = Join-Path $ModRoot "ui\cloud-config.html"
    $LogPath = Join-Path $LogsDir "cloud_router.log"
    $rp = Start-Process -FilePath $RouterExe `
        -ArgumentList "--port", "$BuiltinPort", "--config", "`"$CfgPath`"", "--metrics", "`"$MetricsPath`"", "--ui", "`"$UiPath`"", "--log", "`"$LogPath`"" `
        -WorkingDirectory $ModRoot -WindowStyle Hidden -PassThru
    $rp.Id | Set-Content -Path $RouterPidFile -Force
    "$BuiltinPort" | Set-Content -Path $RouterPortFile -Force
    for ($i = 0; $i -lt 25; $i++) {
        try {
            $h = Invoke-RestMethod -Uri "$BuiltinUrl/health" -TimeoutSec 1 -ErrorAction Stop
            if ($h -and $h.ok) { $builtinAlive = $true; break }
        } catch {}
        Start-Sleep -Milliseconds 200
    }
    if (-not $builtinAlive) { throw "Built-in Cloud Router failed to listen on $BuiltinUrl" }
}
"$BuiltinPort" | Set-Content -Path $RouterPortFile -Force
Write-Host "[cloud-router] Built-in Router ready on $BuiltinUrl" -ForegroundColor Green

# 2. Start FreeLLMAPI Gateway (if built)
$FreeUrl = "http://127.0.0.1:$FreeLlmApiPort"
$FreeEntry = Join-Path $ModRoot "freellmapi\server\dist\index.js"
$NodeCmd = Get-Command node -ErrorAction SilentlyContinue
if (-not $BuiltinOnly -and $NodeCmd -and (Test-Path $FreeEntry)) {
    $freeAlive = $false
    try {
        $fp = Invoke-RestMethod -Uri "$FreeUrl/api/ping" -TimeoutSec 1 -ErrorAction Stop
        if ($fp) { $freeAlive = $true }
    } catch {}
    if (-not $freeAlive) {
        $FreePidFile = Join-Path $LogsDir "freellmapi.pid"
        $FreePortFile = Join-Path $LogsDir "freellmapi.port"
        $FreeOutLog = Join-Path $LogsDir "freellmapi.stdout.log"
        $FreeErrLog = Join-Path $LogsDir "freellmapi.stderr.log"
        $FreeDir = Join-Path $ModRoot "freellmapi"
        $EnvFile = Join-Path $FreeDir ".env"
        if (Test-Path $EnvFile) {
            foreach ($ln in (Get-Content $EnvFile -ErrorAction SilentlyContinue)) {
                if ($ln -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)\s*$') {
                    [Environment]::SetEnvironmentVariable($matches[1], $matches[2], "Process")
                }
            }
        }
        [Environment]::SetEnvironmentVariable("PORT", "$FreeLlmApiPort", "Process")
        [Environment]::SetEnvironmentVariable("HOST", "127.0.0.1", "Process")
        $fProc = Start-Process -FilePath $NodeCmd.Source -ArgumentList "`"$FreeEntry`"" -WorkingDirectory $FreeDir `
            -RedirectStandardOutput $FreeOutLog -RedirectStandardError $FreeErrLog -WindowStyle Hidden -PassThru
        $fProc.Id | Set-Content -Path $FreePidFile -Force
        "$FreeLlmApiPort" | Set-Content -Path $FreePortFile -Force
        for ($i = 0; $i -lt 35; $i++) {
            try {
                $fp = Invoke-RestMethod -Uri "$FreeUrl/api/ping" -TimeoutSec 1 -ErrorAction Stop
                if ($fp) { $freeAlive = $true; break }
            } catch {}
            Start-Sleep -Milliseconds 250
        }
    }
    if ($freeAlive) {
        Write-Host "[cloud-router] FreeLLMAPI Gateway ready on $FreeUrl" -ForegroundColor Green
    } else {
        Write-Warning "[cloud-router] FreeLLMAPI did not respond on $FreeUrl within timeout (check logs\freellmapi.stderr.log)."
    }
}

if ($OpenUi) {
    try { Start-Process "$BuiltinUrl/" | Out-Null } catch {}
    Write-Host "Opened Built-in Router UI: $BuiltinUrl/" -ForegroundColor Cyan
    if (-not $BuiltinOnly -and (Test-Path $FreeEntry)) {
        Write-Host "FreeLLMAPI Dashboard:    $FreeUrl/" -ForegroundColor Cyan
    }
}
