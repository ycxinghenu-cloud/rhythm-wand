$runtimeDir = Join-Path $PSScriptRoot 'runtime'
$recordPath = Join-Path $runtimeDir 'processes.json'
if (-not (Test-Path $recordPath)) { Write-Output 'No recorded relay or tunnel.'; exit }
$records = Get-Content $recordPath -Raw | ConvertFrom-Json
foreach ($item in $records) {
    $process = Get-Process -Id $item.Id -ErrorAction SilentlyContinue
    $savedTime = ([datetime]$item.StartTime).ToUniversalTime()
    if ($process -and $process.Path -eq $item.Path -and $process.StartTime.ToUniversalTime().Ticks -eq $savedTime.Ticks) {
        Stop-Process -Id $process.Id
        Write-Output "Stopped demo helper $($process.Id)"
    }
}
