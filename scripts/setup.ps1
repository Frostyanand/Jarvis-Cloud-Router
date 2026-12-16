param(
    [switch]$ForceBuild,
    [switch]$SkipSeed
)

$ErrorActionPreference = "Stop"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModRoot = (Resolve-Path "$ScriptDir\..").Path
$BinDir = Join-Path $ModRoot "bin"
$LogsDir = Join-Path $ModRoot "logs"
$CfgDir = Join-Path $ModRoot "config"
foreach ($d in @($BinDir, $LogsDir, $CfgDir)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}

$CscExe = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $CscExe)) { throw ".NET Framework 4.0 csc.exe not found at $CscExe" }

Write-Host "=== Setup: Jarvis Cloud Router Module ===" -ForegroundColor Cyan

# 1. Compile Built-in Cloud Router & Unified MCP binary
$RouterSrc = Join-Path $ModRoot "builtin-router\CloudRouterProxy.cs"
$RouterExe = Join-Path $BinDir "cloud-router.exe"
if ($ForceBuild -or -not (Test-Path $RouterExe) -or ((Get-Item $RouterSrc).LastWriteTimeUtc -gt (Get-Item $RouterExe).LastWriteTimeUtc)) {
    Write-Host "Compiling Built-in Cloud Router..." -ForegroundColor Yellow
    & $CscExe /nologo /target:exe /optimize+ /out:"$RouterExe" /r:System.Web.Extensions.dll "$RouterSrc"
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile CloudRouterProxy.cs" }
}
Write-Host "  [OK] cloud-router.exe ready." -ForegroundColor Green

$McpSrc = Join-Path $ScriptDir "src\RouterMcpServer.cs"
$McpExe = Join-Path $BinDir "router-mcp.exe"
if ($ForceBuild -or -not (Test-Path $McpExe) -or ((Get-Item $McpSrc).LastWriteTimeUtc -gt (Get-Item $McpExe).LastWriteTimeUtc)) {
    Write-Host "Compiling Unified Router MCP Server..." -ForegroundColor Yellow
    & $CscExe /nologo /target:exe /optimize+ /out:"$McpExe" /r:System.Web.Extensions.dll "$McpSrc"
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile RouterMcpServer.cs" }
}
Write-Host "  [OK] router-mcp.exe ready." -ForegroundColor Green

# 2. FreeLLMAPI Build & DB Seed
$FreeDir = Join-Path $ModRoot "freellmapi"
$NodeCmd = Get-Command node -ErrorAction SilentlyContinue
if ((Test-Path $FreeDir) -and $NodeCmd) {
    $ServerDist = Join-Path $FreeDir "server\dist\index.js"
    $ClientDist = Join-Path $FreeDir "client\dist\index.html"
    Push-Location $FreeDir
    try {
        if ($ForceBuild -or -not (Test-Path (Join-Path $FreeDir "node_modules"))) {
            Write-Host "Installing FreeLLMAPI dependencies..." -ForegroundColor Yellow
            npm install --no-audit --no-fund
            if ($LASTEXITCODE -ne 0) { throw "FreeLLMAPI npm install failed." }
        }
        if ($ForceBuild -or -not (Test-Path $ServerDist) -or -not (Test-Path $ClientDist)) {
            Write-Host "Building FreeLLMAPI..." -ForegroundColor Yellow
            npm run build
            if ($LASTEXITCODE -ne 0) { throw "FreeLLMAPI build failed." }
        }
    } finally {
        Pop-Location
    }
    if (-not $SkipSeed) {
        $SeedJs = Join-Path $ScriptDir "seed-freellmapi.mjs"
        if (Test-Path $SeedJs) {
            Write-Host "Seeding FreeLLMAPI SQLite DB & MCP config..." -ForegroundColor Yellow
            node "$SeedJs"
            if ($LASTEXITCODE -ne 0) { throw "FreeLLMAPI seed script failed." }
        }
    }
    Write-Host "  [OK] FreeLLMAPI gateway ready." -ForegroundColor Green
} else {
    Write-Warning "Node.js not found or freellmapi/ missing; Built-in Cloud Router remains fully operational."
}

Write-Host "`nCloud Router Module setup complete." -ForegroundColor Green
