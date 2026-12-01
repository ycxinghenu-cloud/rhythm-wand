$ErrorActionPreference='Stop'
$record=Join-Path $PSScriptRoot 'runtime\processes.json'
$ours=$false
$listener=Get-NetTCPConnection -LocalPort 8766 -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener -and (Test-Path -LiteralPath $record)) {
    $records=Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
    foreach($item in $records) {
        $process=Get-Process -Id $item.Id -ErrorAction SilentlyContinue
        if ($process -and $process.Id -eq $listener.OwningProcess -and $process.Path -eq $item.Path -and $process.StartTime.ToUniversalTime().Ticks -eq ([datetime]$item.StartTime).ToUniversalTime().Ticks) { $ours=$true }
    }
}
if (-not $ours) { & (Join-Path $PSScriptRoot 'start.ps1') -NoLaunch -NoBrowser }
Start-Process 'http://127.0.0.1:8766/?updates=1'
