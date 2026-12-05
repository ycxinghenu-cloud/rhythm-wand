param([switch]$NoLaunch, [switch]$Editor, [switch]$NoTunnel, [switch]$NoBrowser,
      [string]$LanAddress, [ValidateSet('http2','quic','auto')][string]$TunnelProtocol='http2')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$runtimeDir = Join-Path $PSScriptRoot 'runtime'
New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null
. (Join-Path $PSScriptRoot 'network.ps1')
$pythonPath = Get-WandPython
$portableBuild = Test-Path -LiteralPath (Join-Path $projectRoot 'release.json')
if ($portableBuild) {
    & $pythonPath (Join-Path $PSScriptRoot 'update_worker.py') --recover $projectRoot
    if ($LASTEXITCODE -ne 0) { throw 'An interrupted update could not be restored. See browser/runtime/update-status.json.' }
}
# A local result-page preview does not need a LAN address. Avoid querying
# physical adapters when the relay is explicitly started without Unity/tunnel.
$selectedLan = if ($NoLaunch -and $NoTunnel) {
    [pscustomobject]@{ Address = ''; Interface = 'local-only' }
} else {
    Get-WandLanAddress $LanAddress
}
$tunnelPath = if (-not $NoTunnel) { Get-WandTunnel } else { $null }
$gamePath = Join-Path $projectRoot 'Build\BrowserControl\RhythmWand.exe'
if (-not $NoLaunch) {
    if ($Editor) { $unityPath = Get-WandUnityEditor }
    elseif (-not (Test-Path -LiteralPath $gamePath)) {
        if ($portableBuild) { throw 'Game files are missing. Extract the complete playable ZIP; Unity installation is not required.' }
        & (Join-Path $PSScriptRoot 'build.ps1')
    }
}
$reuseGame=$false
if (-not $NoLaunch) {
    $owners=@(Get-NetUDPEndpoint -LocalPort 5005 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)
    foreach ($ownerId in $owners) {
        $owner=Get-Process -Id $ownerId -ErrorAction SilentlyContinue
        if ($owner -and $owner.Path -eq $gamePath) { $reuseGame=$true }
        else { throw 'UDP 5005 is already used by another game/editor. Close it, or run browser/start.ps1 -NoLaunch to use a Unity scene already in Play mode.' }
    }
}
# Restart only helpers recorded by this folder. Never kill an arbitrary port owner.
if (Test-Path -LiteralPath (Join-Path $runtimeDir 'processes.json')) { & (Join-Path $PSScriptRoot 'stop.ps1') }
if (Get-NetTCPConnection -LocalPort 8766 -State Listen -ErrorAction SilentlyContinue) {
    throw 'TCP 8766 is occupied by another process. Close that instance before starting.'
}
if (Get-NetUDPEndpoint -LocalPort 8767 -ErrorAction SilentlyContinue) {
    throw 'UDP 8767 is occupied by another process. Close that instance before starting.'
}
$oldPythonPath=$env:PYTHONPATH
try {
    $env:PYTHONPATH=Join-Path $PSScriptRoot 'vendor'
    & $pythonPath -c 'import aiohttp, aiortc, aioice, qrcode, PIL' 2>$null
    $dependenciesReady=$LASTEXITCODE -eq 0
} catch { $dependenciesReady=$false } finally { $env:PYTHONPATH=$oldPythonPath }
if (-not $dependenciesReady) {
    if ($portableBuild) { throw 'Bundled connection components are incomplete. Extract the complete playable ZIP; do not install Python or use pip.' }
    & $pythonPath -m pip install --target (Join-Path $PSScriptRoot 'vendor') -r (Join-Path $PSScriptRoot 'requirements.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Python dependencies could not be installed. Use Python 3.12 x64; see browser/README.md.' }
}
$started=@()
function Remember-Process($process,[string]$executablePath) {
    $script:started += [pscustomobject]@{Id=$process.Id;StartTime=$process.StartTime.ToUniversalTime().ToString('o');Path=[IO.Path]::GetFullPath($executablePath)}
    $script:started | ConvertTo-Json | Set-Content (Join-Path $runtimeDir 'processes.json') -Encoding utf8
}
try {
    'http://127.0.0.1:8766' | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
    $prior=@{}
    foreach ($name in @('WAND_LAN_IP','WAND_HTTP_PORT','WAND_POSE_PORT','WAND_ACK_PORT')) { $prior[$name]=[Environment]::GetEnvironmentVariable($name,'Process') }
    try {
        $env:WAND_LAN_IP=$selectedLan.Address
        $env:WAND_HTTP_PORT='8766'; $env:WAND_POSE_PORT='5005'; $env:WAND_ACK_PORT='8767'
        $relayArgs=@('-u',('"'+(Join-Path $PSScriptRoot 'relay.py')+'"'))
        if ($NoLaunch -and $NoTunnel) {
            # Windows PowerShell 5 can fail while building redirected process
            # environments when PATH and Path differ only by case. Local
            # result previews do not need relay logs, so avoid that code path.
            $relay=Start-Process -FilePath $pythonPath -ArgumentList $relayArgs -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru
        } else {
            $relay=Start-Process -FilePath $pythonPath -ArgumentList $relayArgs -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'relay.log') -RedirectStandardError (Join-Path $runtimeDir 'relay-error.log')
        }
    } finally { foreach ($name in $prior.Keys) { [Environment]::SetEnvironmentVariable($name,$prior[$name],'Process') } }
    Remember-Process $relay $pythonPath
    $ready=$false
    for ($attempt=0;$attempt -lt 30;$attempt++) {
        if ($relay.HasExited) { throw 'Browser relay exited. See browser/runtime/relay-error.log.' }
        try { $null=Invoke-RestMethod 'http://127.0.0.1:8766/info' -TimeoutSec 1; $ready=$true; break } catch { Start-Sleep -Milliseconds 200 }
    }
    if (-not $ready) { throw 'Browser relay is not responding. See browser/runtime/relay-error.log.' }
    if (-not $NoTunnel) {
        $tunnel=Start-Process -FilePath $tunnelPath -ArgumentList @('tunnel','--url','http://127.0.0.1:8766','--no-autoupdate','--protocol',$TunnelProtocol,'--edge-ip-version','4') -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'tunnel-output.log') -RedirectStandardError (Join-Path $runtimeDir 'tunnel.log')
        Remember-Process $tunnel $tunnelPath
        $publicAddress=$null
        for ($attempt=0;$attempt -lt 45;$attempt++) {
            Start-Sleep -Seconds 1
            if ($tunnel.HasExited) { throw 'HTTPS tunnel exited. See browser/runtime/tunnel.log.' }
            $logText=Get-Content (Join-Path $runtimeDir 'tunnel.log') -Raw -ErrorAction SilentlyContinue
            $publicAddress=Get-WandTunnelAddress $logText
            if ($publicAddress -and $logText -match 'Registered tunnel connection') { break }
        }
        if (-not $publicAddress -or $logText -notmatch 'Registered tunnel connection') { throw 'HTTPS tunnel did not connect within 45 seconds. Check browser/runtime/tunnel.log and Internet access.' }
        $publicAddress | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
    } else { Write-Warning 'NoTunnel is for local testing only. Phones require the HTTPS QR link.' }
    Write-Output "LAN motion only: $($selectedLan.Address) on $($selectedLan.Interface)."
    Write-Output 'Desktop menu: http://127.0.0.1:8766/'
    Write-Output 'Pairing page: http://127.0.0.1:8766/pair (P1 / P2)'
    if (-not $NoLaunch -and -not $reuseGame) {
        if ($Editor) { Start-Process -FilePath $unityPath -ArgumentList @('-projectPath',('"'+(Join-Path $projectRoot 'Unity_Project_MusicGame')+'"')) }
        else { Start-Process -FilePath $gamePath -WorkingDirectory (Split-Path $gamePath) -ArgumentList @('-screen-fullscreen','0','-screen-width','1280','-screen-height','720') }
    }
    if (-not $NoBrowser) { Start-Process 'http://127.0.0.1:8766/' }
} catch {
    if ($started.Count) { & (Join-Path $PSScriptRoot 'stop.ps1') }
    throw
}
