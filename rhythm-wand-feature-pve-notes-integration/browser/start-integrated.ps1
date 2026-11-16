param([switch]$Rebuild,[switch]$NoTunnel,[switch]$NoBrowser)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
$taskExe=Join-Path $taskRoot 'Build\BrowserControl\RhythmWand.exe'
if($Rebuild -or -not (Test-Path -LiteralPath $taskExe)) { & (Join-Path $PSScriptRoot 'build.ps1') }
& (Join-Path $PSScriptRoot 'start.ps1') -NoLaunch -NoTunnel:$NoTunnel -NoBrowser:$NoBrowser
