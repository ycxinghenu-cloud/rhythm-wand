param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($GameRoot)
if (-not (Test-Path -LiteralPath (Join-Path $root 'release.json'))) { throw 'Not a packaged Rhythm Wand installation.' }
$game=[IO.Path]::GetFullPath((Join-Path $root 'Build\BrowserControl\RhythmWand.exe'))
# Only the game in this exact installation. Other versions/editors are not touched.
foreach($process in @(Get-Process -Name RhythmWand -ErrorAction SilentlyContinue)) {
    if ($process.Path -eq $game) {
        $null=$process.CloseMainWindow()
        if (-not $process.WaitForExit(5000)) { Stop-Process -Id $process.Id -ErrorAction Stop; $process.WaitForExit(5000) | Out-Null }
    }
}
$recordPath=Join-Path $root 'browser\runtime\processes.json'
if (Test-Path -LiteralPath $recordPath) {
    $records=Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
    foreach($item in $records) {
        $process=Get-Process -Id $item.Id -ErrorAction SilentlyContinue
        if ($process -and $process.Path -eq $item.Path -and $process.StartTime.ToUniversalTime().Ticks -eq ([datetime]$item.StartTime).ToUniversalTime().Ticks) {
            Stop-Process -Id $process.Id -ErrorAction Stop
            $process.WaitForExit(5000) | Out-Null
        }
    }
}
