param([switch]$Rebuild,[switch]$NoTunnel,[switch]$NoBrowser,[switch]$QuickTunnel,[string]$PairingUrl=$env:WAND_PAIRING_URL)
$ErrorActionPreference='Stop'
$taskRoot=Split-Path $PSScriptRoot -Parent
if (Test-Path -LiteralPath (Join-Path $taskRoot 'windows-x64')) {
    & (Join-Path $PSScriptRoot 'prepare-windows.ps1') -SkipGame:$Rebuild
}
$taskExe=Join-Path $taskRoot 'Build\BrowserControl\RhythmWand.exe'
# AI辅助：协助排查更新源码后仍运行旧程序的情况，区分复用已有构建与显式重新构建。
if($Rebuild -or -not (Test-Path -LiteralPath $taskExe)) { & (Join-Path $PSScriptRoot 'build.ps1') }
& (Join-Path $PSScriptRoot 'start.ps1') -NoLaunch -NoTunnel:$NoTunnel -NoBrowser:$NoBrowser -QuickTunnel:$QuickTunnel -PairingUrl $PairingUrl
