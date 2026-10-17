param([switch]$NoLaunch, [switch]$Editor, [switch]$NoTunnel, [string]$LanAddress, [ValidateSet('http2','quic','auto')][string]$TunnelProtocol='http2')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$runtimeDir = Join-Path $PSScriptRoot 'runtime'
New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null
. (Join-Path $PSScriptRoot 'network.ps1')
$pythonPath = Get-WandPython
$selectedLan = Get-WandLanAddress $LanAddress
Write-Output "LAN motion only: $($selectedLan.Address) on $($selectedLan.Interface). No public motion fallback."
$tunnelPath = if (-not $NoTunnel) { Get-WandTunnel } else { $null }
$unityPath = if ($Editor -and -not $NoLaunch) { Get-WandUnityEditor } else { $null }
if (-not $NoLaunch -and -not $Editor -and -not (Test-Path (Join-Path $projectRoot 'Build\PhoneGyro.exe'))) {
    throw 'Build/PhoneGyro.exe is missing. Run Tools/build.ps1 first, or use -NoLaunch and click Play in Unity. See README.md.'
}
if (Get-NetTCPConnection -LocalPort 8765 -State Listen -ErrorAction SilentlyContinue) { throw 'Port 8765 is in use. Run Tools/stop.ps1 before restarting this demo.' }
if (-not (Test-Path (Join-Path $PSScriptRoot 'vendor\aiohttp')) -or -not (Test-Path (Join-Path $PSScriptRoot 'vendor\aiortc'))) {
    & $pythonPath -m pip install --target (Join-Path $PSScriptRoot 'vendor') -r (Join-Path $PSScriptRoot 'requirements.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Python dependency installation failed.' }
}
$started = @()
function Remember-Process($process, [string]$executablePath) {
    # Process.Path can be null immediately after Start-Process; keep the known launch path.
    $script:started += [pscustomobject]@{Id=$process.Id;StartTime=$process.StartTime.ToUniversalTime().ToString('o');Path=[System.IO.Path]::GetFullPath($executablePath)}
    $script:started | ConvertTo-Json | Set-Content (Join-Path $runtimeDir 'processes.json') -Encoding utf8
}
try {
    'http://127.0.0.1:8765' | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
    $previousLanSetting = $env:WAND_LAN_IP
    try {
        $env:WAND_LAN_IP = $selectedLan.Address
        $relay = Start-Process -FilePath $pythonPath -ArgumentList @('-u',('"' + (Join-Path $PSScriptRoot 'relay.py') + '"')) -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'relay.log') -RedirectStandardError (Join-Path $runtimeDir 'relay-error.log')
    } finally { $env:WAND_LAN_IP = $previousLanSetting }
    Remember-Process $relay $pythonPath
    if (-not $NoTunnel) {
        $tunnel = Start-Process -FilePath $tunnelPath -ArgumentList @('tunnel','--url','http://127.0.0.1:8765','--no-autoupdate','--protocol',$TunnelProtocol,'--edge-ip-version','4') -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'tunnel-output.log') -RedirectStandardError (Join-Path $runtimeDir 'tunnel.log')
        Remember-Process $tunnel $tunnelPath
        $publicAddress = $null
        for ($attempt=0; $attempt -lt 45; $attempt++) {
            Start-Sleep -Seconds 1
            $logText = Get-Content (Join-Path $runtimeDir 'tunnel.log') -Raw -ErrorAction SilentlyContinue
            if ($tunnel.HasExited) { throw 'HTTPS tunnel exited. Check Tools/runtime/tunnel.log.' }
            $publicAddress = Get-WandTunnelAddress $logText
            if ($publicAddress -and $logText -match 'Registered tunnel connection') { break }
        }
        if (-not $publicAddress -or $logText -notmatch 'Registered tunnel connection') { throw 'HTTPS tunnel is not connected after 45 seconds. Check the network and Tools/runtime/tunnel.log, then retry.' }
        $publicAddress | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
        Write-Output "Phone HTTPS (page/signaling only): $publicAddress"
    }
    Write-Output 'Pairing page: http://127.0.0.1:8765/pair'
    if (-not $NoLaunch) {
        if ($Editor) {
            Start-Process -FilePath $unityPath -ArgumentList @('-projectPath',('"'+$projectRoot+'"'))
        } elseif (Test-Path (Join-Path $projectRoot 'Build\PhoneGyro.exe')) {
            Start-Process -FilePath (Join-Path $projectRoot 'Build\PhoneGyro.exe') -WorkingDirectory $projectRoot
        }
    }
} catch {
    foreach ($item in $started) { Stop-Process -Id $item.Id -ErrorAction SilentlyContinue }
    throw
}
