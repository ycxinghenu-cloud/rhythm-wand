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
# The updater runs from a temporary folder. Use the installed project's own stop and ownership checks.
& (Join-Path $root 'browser\stop.ps1')
