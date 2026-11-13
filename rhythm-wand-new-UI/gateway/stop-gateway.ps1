param(
  [int]$Port = 8080,
  [int]$UdpPort = 5005
)

$ErrorActionPreference = "Stop"
$tcpRows = @(netstat -ano | Select-String (":$Port\s+.*LISTENING\s+(\d+)$"))
$pids = @()
foreach ($row in $tcpRows) {
  if ($row.Matches.Count -gt 0) {
    $pids += [int]$row.Matches[0].Groups[1].Value
  }
}
$pids = $pids | Sort-Object -Unique
if ($pids.Count -eq 0) {
  Write-Host "No TCP listener found on port $Port."
  exit 0
}

foreach ($pidValue in $pids) {
  $process = Get-Process -Id $pidValue -ErrorAction SilentlyContinue
  if ($process -and $process.ProcessName -eq "node") {
    Write-Host "Stopping Node gateway PID $pidValue listening on TCP $Port..."
    Stop-Process -Id $pidValue -Force
  } else {
    Write-Warning "Port $Port is owned by PID $pidValue ($($process.ProcessName)); leaving it untouched."
  }
}
Write-Host "Done. UDP $UdpPort is local-only and is released when its gateway process exits."
