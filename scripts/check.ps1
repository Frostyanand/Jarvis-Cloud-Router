$ErrorActionPreference = "Stop"
[System.Net.WebRequest]::DefaultWebProxy = $null
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModRoot = (Resolve-Path "$ScriptDir\..").Path

$routerExe = Join-Path $ModRoot "bin\cloud-router.exe"
$mcpExe = Join-Path $ModRoot "bin\router-mcp.exe"
$freeEntry = Join-Path $ModRoot "freellmapi\server\dist\index.js"
$clientCfg = Join-Path $ModRoot "config\freellmapi_client.json"

Write-Host "  Built-in Binary : $(if (Test-Path $routerExe) {'OK'} else {'MISSING'})" -ForegroundColor $(if (Test-Path $routerExe) {'Green'} else {'Red'})
Write-Host "  Unified MCP     : $(if (Test-Path $mcpExe) {'OK'} else {'MISSING'})" -ForegroundColor $(if (Test-Path $mcpExe) {'Green'} else {'Red'})
Write-Host "  FreeLLMAPI Dist : $(if (Test-Path $freeEntry) {'OK'} else {'NOT BUILT'})" -ForegroundColor $(if (Test-Path $freeEntry) {'Green'} else {'Yellow'})
Write-Host "  FreeLLMAPI Key  : $(if (Test-Path $clientCfg) {'CONFIGURED'} else {'MISSING'})" -ForegroundColor $(if (Test-Path $clientCfg) {'Green'} else {'Yellow'})

$bPortFile = Join-Path $ModRoot "logs\cloud_router.port"
$bUrl = "http://127.0.0.1:11437"
if (Test-Path $bPortFile) {
    $bp = (Get-Content $bPortFile -Raw).Trim()
    if ($bp -match '^\d+$') { $bUrl = "http://127.0.0.1:$bp" }
}
$bRunning = $false
foreach ($candUrl in (@($bUrl) + @(11437..11442 | Where-Object { $_ -ne 11440 } | ForEach-Object { "http://127.0.0.1:$_" }))) {
    try {
        $st = Invoke-RestMethod -Uri "$candUrl/api/status" -TimeoutSec 2 -ErrorAction Stop
        Write-Host "  Built-in Daemon : RUNNING on $candUrl ($($st.tiers.Count) tiers)" -ForegroundColor Green
        $bRunning = $true
        break
    } catch {}
}
if (-not $bRunning) {
    Write-Host "  Built-in Daemon : STOPPED (start with START.bat)" -ForegroundColor DarkYellow
}

try {
    $fp = Invoke-RestMethod -Uri "http://127.0.0.1:3001/api/ping" -TimeoutSec 2 -ErrorAction Stop
    Write-Host "  FreeLLMAPI      : RUNNING on :3001" -ForegroundColor Green
} catch {
    Write-Host "  FreeLLMAPI      : STOPPED (start with START.bat)" -ForegroundColor DarkYellow
}
