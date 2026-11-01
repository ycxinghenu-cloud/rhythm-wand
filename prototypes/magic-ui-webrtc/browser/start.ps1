param([switch]$NoLaunch, [switch]$NoBrowser, [switch]$NoTunnel,
      [string]$LanAddress, [ValidateSet('http2','quic','auto')][string]$TunnelProtocol='http2')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
$runtimeDir=Join-Path $PSScriptRoot 'runtime'
New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null
. (Join-Path $PSScriptRoot 'network.ps1')
$pythonPath=Get-WandPython
$lan=Get-WandLanAddress $LanAddress
$tunnelPath=if(-not $NoTunnel){Get-WandTunnel}else{$null}
if(Test-Path -LiteralPath (Join-Path $runtimeDir 'processes.json')){ & (Join-Path $PSScriptRoot 'stop.ps1') }
$portOwners=@()
for($attempt=0;$attempt -lt 20;$attempt++){
    $portOwners=@(Get-NetTCPConnection -LocalPort 8766 -State Listen -ErrorAction SilentlyContinue)
    if(-not $portOwners.Count){break}
    # Stop-Process and socket teardown need not become visible at the same instant.
    Start-Sleep -Milliseconds 250
}
if($portOwners.Count){
    $ownerIds=($portOwners.OwningProcess | Sort-Object -Unique) -join ', '
    throw "TCP 8766 is still occupied (PID: $ownerIds). Close that connection service, then retry. This launcher will not stop unrelated programs."
}
$oldPythonPath=$env:PYTHONPATH
try {
    $env:PYTHONPATH=Join-Path $PSScriptRoot 'vendor'
    & $pythonPath -c 'import aiohttp, aiortc, aioice, qrcode, PIL' 2>$null
    $ready=$LASTEXITCODE -eq 0
} catch { $ready=$false } finally { $env:PYTHONPATH=$oldPythonPath }
if(-not $ready){
    & $pythonPath -m pip install --target (Join-Path $PSScriptRoot 'vendor') -r (Join-Path $PSScriptRoot 'requirements.txt')
    if($LASTEXITCODE -ne 0){throw 'Python dependencies could not be installed. Use Python 3.12 x64; see browser/README.md.'}
}
$started=@()
function Remember-Process($process,[string]$executablePath){
    $script:started += [pscustomobject]@{Id=$process.Id;StartTime=$process.StartTime.ToUniversalTime().ToString('o');Path=[IO.Path]::GetFullPath($executablePath)}
    $script:started | ConvertTo-Json | Set-Content (Join-Path $runtimeDir 'processes.json') -Encoding utf8
}
try {
    # No local-HTTP phone URL is ever advertised while waiting for the tunnel.
    '' | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
    $prior=@{}
    foreach($name in @('WAND_LAN_IP','WAND_HTTP_PORT','WAND_POSE_PORT','WAND_RUNTIME')){$prior[$name]=[Environment]::GetEnvironmentVariable($name,'Process')}
    try {
        $env:WAND_LAN_IP=$lan.Address
        $env:WAND_HTTP_PORT='8766';$env:WAND_POSE_PORT='5005';$env:WAND_RUNTIME=$runtimeDir
        $relay=Start-Process -FilePath $pythonPath -ArgumentList @('-u',('"'+(Join-Path $PSScriptRoot 'relay.py')+'"')) -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'relay.log') -RedirectStandardError (Join-Path $runtimeDir 'relay-error.log')
    } finally {foreach($name in $prior.Keys){[Environment]::SetEnvironmentVariable($name,$prior[$name],'Process')}}
    Remember-Process $relay $pythonPath
    $ready=$false
    for($attempt=0;$attempt -lt 30;$attempt++){
        if($relay.HasExited){throw 'Python relay exited. See browser/runtime/relay-error.log.'}
        try {$null=Invoke-RestMethod 'http://127.0.0.1:8766/info' -TimeoutSec 1;$ready=$true;break}catch{Start-Sleep -Milliseconds 200}
    }
    if(-not $ready){throw 'Python relay did not respond. See browser/runtime/relay-error.log.'}
    if(-not $NoTunnel){
        $tunnel=Start-Process -FilePath $tunnelPath -ArgumentList @('tunnel','--url','http://127.0.0.1:8766','--no-autoupdate','--protocol',$TunnelProtocol,'--edge-ip-version','4') -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'tunnel-output.log') -RedirectStandardError (Join-Path $runtimeDir 'tunnel.log')
        Remember-Process $tunnel $tunnelPath
        $address=$null
        for($attempt=0;$attempt -lt 45;$attempt++){
            Start-Sleep -Seconds 1
            if($tunnel.HasExited){throw 'HTTPS tunnel exited. See browser/runtime/tunnel.log.'}
            $log=Get-Content (Join-Path $runtimeDir 'tunnel.log') -Raw -ErrorAction SilentlyContinue
            $address=Get-WandTunnelAddress $log
            if($address -and $log -match 'Registered tunnel connection'){break}
        }
        if(-not $address -or $log -notmatch 'Registered tunnel connection'){throw 'HTTPS tunnel could not connect. Check Internet access and browser/runtime/tunnel.log.'}
        $address | Set-Content (Join-Path $runtimeDir 'public-url.txt') -Encoding ascii
    } else {Write-Warning 'Local UI testing only: no phone QR is shown without an HTTPS tunnel.'}
    Write-Output "LAN motion only: $($lan.Address) on $($lan.Interface). No public motion fallback."
    Write-Output 'Magic UI: http://127.0.0.1:8766/ - choose the two-player menu and scan the same QR with both phones.'
    Write-Output 'Open THIS Unity project, open Assets/Scenes/MotionMappingDemo.unity, then Play.'
    if(-not $NoBrowser){Start-Process 'http://127.0.0.1:8766/'}
} catch {
    if($started.Count){& (Join-Path $PSScriptRoot 'stop.ps1')}
    throw
}
