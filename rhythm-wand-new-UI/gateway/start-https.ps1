param([int]$Port = 8443)

$ErrorActionPreference = "Stop"
$gatewayRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$addresses = Get-NetIPAddress -AddressFamily IPv4 -PrefixOrigin Dhcp -ErrorAction SilentlyContinue |
  Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } |
  Sort-Object @{Expression={ if ($_.IPAddress -like "192.168.*") { 0 } elseif ($_.InterfaceAlias -match "Wi-Fi|WLAN|Wireless|无线|热点") { 1 } else { 10 } }}
$ip = $addresses | Select-Object -First 1 -ExpandProperty IPAddress
if (-not $ip) { throw "No active LAN IPv4 address was found." }

$certDir = Join-Path $gatewayRoot "cert"
New-Item -ItemType Directory -Force -Path $certDir | Out-Null
$pfxPath = Join-Path $certDir "gateway-$($ip.Replace('.', '-')).pfx"
$dnsNames = @("localhost", $ip)
$existing = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq "CN=$ip" -and $_.NotAfter -gt (Get-Date).AddDays(1) } | Select-Object -First 1
if (-not $existing) {
  $existing = New-SelfSignedCertificate -DnsName $dnsNames -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(2) -FriendlyName "MusicGame local gateway ($ip)"
}
$password = ConvertTo-SecureString -String "musicgame-local" -Force -AsPlainText
Export-PfxCertificate -Cert $existing -FilePath $pfxPath -Password $password | Out-Null

$env:PORT = "$Port"
$env:HTTPS_PFX = $pfxPath
$env:HTTPS_PFX_PASSWORD = "musicgame-local"
$env:HOST_IP = $ip
Write-Host "HTTPS gateway will use https://$ip`:$Port"
Write-Host "On the Android phone, open the certificate warning and continue once; then sensor APIs can run in a secure context."
& node (Join-Path $gatewayRoot "server.mjs")
