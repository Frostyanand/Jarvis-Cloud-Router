$ErrorActionPreference = "SilentlyContinue"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModRoot = (Resolve-Path "$ScriptDir\..").Path
$LogsDir = Join-Path $ModRoot "logs"

function Stop-ByPidFile($pidFile, $expectedProcNames) {
    if (-not (Test-Path $pidFile)) { return $false }
    $raw = (Get-Content $pidFile -Raw).Trim()
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
    if ($raw -match '^\d+$') {
        $p = Get-Process -Id ([int]$raw) -ErrorAction SilentlyContinue
        if ($p -and ($expectedProcNames -contains $p.ProcessName.ToLowerInvariant())) {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            return $true
        }
    }
    return $false
}

$s1 = Stop-ByPidFile (Join-Path $LogsDir "cloud_router.pid") @("cloud-router")
$s2 = Stop-ByPidFile (Join-Path $LogsDir "freellmapi.pid") @("node")

# Secondary safeguard by ports held by this module's binaries
foreach ($port in 11437..11442) {
    if ($port -eq 11440) { continue }
    $conns = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue
    foreach ($c in $conns) {
        $p = Get-Process -Id $c.OwningProcess -ErrorAction SilentlyContinue
        if ($p -and $p.ProcessName -ieq "cloud-router") {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            $s1 = $true
        }
    }
}

$FreePortFile = Join-Path $LogsDir "freellmapi.port"
$freePort = 3001
if (Test-Path $FreePortFile) {
    $fpRaw = (Get-Content $FreePortFile -Raw).Trim()
    if ($fpRaw -match '^\d+$') { $freePort = [int]$fpRaw }
}
$fConns = Get-NetTCPConnection -LocalPort $freePort -State Listen -ErrorAction SilentlyContinue
foreach ($c in $fConns) {
    $p = Get-Process -Id $c.OwningProcess -ErrorAction SilentlyContinue
    if ($p -and $p.ProcessName -ieq "node") {
        $cmdLine = (Get-CimInstance Win32_Process -Filter "ProcessId=$($p.Id)" -ErrorAction SilentlyContinue).CommandLine
        if ($cmdLine -and $cmdLine -like "*cloud-router*freellmapi*") {
            Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
            $s2 = $true
        }
    }
}
Remove-Item (Join-Path $LogsDir "cloud_router.port") -Force -ErrorAction SilentlyContinue

Write-Host "[cloud-router] Stopped (builtin=$s1, freellmapi=$s2)." -ForegroundColor Green
exit 0
