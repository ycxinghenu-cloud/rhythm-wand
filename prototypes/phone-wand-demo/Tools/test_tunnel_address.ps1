$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'network.ps1')
$failure = 'failed to request quick Tunnel: Post "https://api.trycloudflare.com/tunnel": context deadline exceeded'
if (Get-WandTunnelAddress $failure) { throw 'API error URL must not become a phone address.' }
if (Get-WandTunnelAddress '2026-10-16 INF | https://api.trycloudflare.com |') { throw 'API hostname must always be rejected.' }
if (Get-WandTunnelAddress '') { throw 'Empty log must not yield an address.' }
$success = "2026-10-16 INF +---------------------------------------+`n2026-10-16 INF | https://sample-wand-test.trycloudflare.com |"
if ((Get-WandTunnelAddress $success) -ne 'https://sample-wand-test.trycloudflare.com') { throw 'Success URL was not recognized.' }
if ((Get-WandTunnelAddress ($failure+"`n"+$success)) -ne 'https://sample-wand-test.trycloudflare.com') { throw 'Earlier error URL contaminated the success URL.' }
Write-Output 'PASS: only boxed Quick Tunnel URL accepted; API errors and empty logs rejected.'
