# Run as administrator once. Only permit this project's Python on the selected LAN adapter.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'network.ps1')
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Right-click the hotspot firewall shortcut and choose Run as administrator.'
}
$pythonPath = Get-WandPython
$lan = Get-WandLanAddress
# Stable rule ID retained for computers that already granted LAN access.
$ruleName = 'RhythmWand-BrowserComparison-WebRTC'
$existing = Get-NetFirewallRule -Name $ruleName -ErrorAction SilentlyContinue
if ($existing) {
    $existing | Set-NetFirewallRule -Enabled True -Direction Inbound -Action Allow -Protocol UDP -Program $pythonPath -RemoteAddress LocalSubnet -InterfaceAlias $lan.Interface -Profile Any
} else {
    New-NetFirewallRule -Name $ruleName -DisplayName 'Rhythm Wand - LAN motion only' -Direction Inbound -Action Allow -Protocol UDP -Program $pythonPath -RemoteAddress LocalSubnet -InterfaceAlias $lan.Interface -Profile Any | Out-Null
}
Write-Output "Allowed LAN UDP for $pythonPath on $($lan.Interface). Firewall remains enabled."
