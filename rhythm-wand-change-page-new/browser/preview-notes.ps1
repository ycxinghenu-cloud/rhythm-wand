param([switch]$Phone, [switch]$Rebuild)
$ErrorActionPreference = 'Stop'
$noteRoot = Split-Path $PSScriptRoot -Parent
$noteExe = Join-Path $noteRoot 'Build\BrowserControl\RhythmWand.exe'
$noteSource = Join-Path $noteRoot 'Unity_Project_MusicGame\Assets\StreamingAssets\Notes\practice-notes.json'
$noteTarget = Join-Path $noteRoot 'Build\BrowserControl\RhythmWand_Data\StreamingAssets\Notes\practice-notes.json'
if ($Rebuild -or -not (Test-Path -LiteralPath $noteExe)) {
    & (Join-Path $PSScriptRoot 'build.ps1')
}
# Keep the local source chart authoritative; no network or control settings are changed.
$null = Get-Content -LiteralPath $noteSource -Raw -Encoding UTF8 | ConvertFrom-Json
New-Item -ItemType Directory -Path (Split-Path $noteTarget -Parent) -Force | Out-Null
Copy-Item -LiteralPath $noteSource -Destination $noteTarget -Force
if ($Phone) {
    & (Join-Path $PSScriptRoot 'start.ps1')
} else {
    $noteRunning = @(Get-Process -Name RhythmWand -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $noteExe })
    if ($noteRunning.Count -eq 0) {
        Start-Process -FilePath $noteExe -WorkingDirectory (Split-Path $noteExe) -WindowStyle Normal -ArgumentList @('-screen-fullscreen','0','-screen-width','1600','-screen-height','900')
    }
    Write-Output 'F2 = mouse preview; Enter = start; Space = pause; R = reload chart.'
    Write-Output 'If the game is already running, press R to load the copied chart.'
}
