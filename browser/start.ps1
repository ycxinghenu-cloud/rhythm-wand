param([switch]$NoLaunch, [switch]$Editor, [switch]$NoTunnel, [switch]$NoBrowser,
      [string]$LanAddress, [ValidateSet('http2','quic','auto')][string]$TunnelProtocol='http2',
      [switch]$QuickTunnel, [string]$PairingUrl = $env:WAND_PAIRING_URL)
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
$selectedLan = Get-WandLanAddress $LanAddress
$tunnelMode = if ($NoTunnel) { 'off' } elseif ($QuickTunnel) { 'quick' } else { 'hosted' }
$pairingOrigin = ''
if ($tunnelMode -eq 'hosted') {
    if (-not $PairingUrl) { $PairingUrl = 'https://play.rhythmwand.dev' }
    $parsed = $null
    if (-not [Uri]::TryCreate($PairingUrl, [UriKind]::Absolute, [ref]$parsed) -or
        $parsed.Scheme -ne 'https' -or $parsed.UserInfo -or $parsed.Query -or $parsed.Fragment -or $parsed.AbsolutePath -ne '/') {
        throw 'PairingUrl must be an HTTPS origin, for example https://play.rhythmwand.dev.'
    }
    $pairingOrigin = $parsed.GetLeftPart([UriPartial]::Authority)
}
$tunnelPath = ''
if ($tunnelMode -eq 'quick') {
    try { $tunnelPath = Get-WandTunnel }
    catch { Write-Warning '未找到扫码工具 cloudflared.exe。电脑菜单仍可使用。请检查 browser\bin 或 WAND_CLOUDFLARED，补齐后再双击启动。' }
}
$gamePath = Join-Path $projectRoot 'Build\BrowserControl\RhythmWand.exe'
if (-not $NoLaunch) {
    if ($Editor) { $unityPath = Get-WandUnityEditor }
    elseif (-not (Test-Path -LiteralPath $gamePath)) {
        if ($portableBuild) { throw 'Game files are missing. Extract the complete playable ZIP; Unity installation is not required.' }
        & (Join-Path $PSScriptRoot 'build.ps1')
    }
}

function Start-WandRelay {
    $oldPythonPath = $env:PYTHONPATH
    try {
        $env:PYTHONPATH = Join-Path $PSScriptRoot 'vendor'
        & $pythonPath -c 'import aiohttp, aiortc, aioice, qrcode, PIL' 2>$null
        $dependenciesReady = $LASTEXITCODE -eq 0
    } catch { $dependenciesReady = $false } finally { $env:PYTHONPATH = $oldPythonPath }
    if (-not $dependenciesReady) {
        if ($portableBuild) { throw 'Bundled connection components are incomplete. Extract the complete playable ZIP; do not install Python or use pip.' }
        & $pythonPath -m pip install --target (Join-Path $PSScriptRoot 'vendor') -r (Join-Path $PSScriptRoot 'requirements.txt')
        if ($LASTEXITCODE -ne 0) { throw 'Python dependencies could not be installed. Use Python 3.12 x64; see browser/README.md.' }
    }

    $relayPath = Join-Path $PSScriptRoot 'relay.py'
    $prior = @{}
    $settings = @{
        WAND_LAN_IP=$selectedLan.Address; WAND_HTTP_PORT='8766'; WAND_POSE_PORT='5005'; WAND_ACK_PORT='8767'
        WAND_TUNNEL_MODE=$tunnelMode; WAND_TUNNEL_EXE=$tunnelPath; WAND_TUNNEL_PROTOCOL=$TunnelProtocol; WAND_PAIRING_URL=$pairingOrigin
    }
    try {
        foreach ($name in $settings.Keys) {
            $prior[$name] = [Environment]::GetEnvironmentVariable($name,'Process')
            [Environment]::SetEnvironmentVariable($name,$settings[$name],'Process')
        }
        $relay = Start-Process -FilePath $pythonPath -ArgumentList @('-u',('"'+$relayPath+'"')) -WorkingDirectory $projectRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runtimeDir 'relay.log') -RedirectStandardError (Join-Path $runtimeDir 'relay-error.log')
    } finally {
        foreach ($name in $prior.Keys) { [Environment]::SetEnvironmentVariable($name,$prior[$name],'Process') }
    }
    $recordPath = Join-Path $runtimeDir 'processes.json'
    $recordWritten = $false
    try {
        if ($relay.HasExited) { throw 'Browser relay exited. See browser/runtime/relay-error.log.' }
        $record = [pscustomobject]@{
            Id=$relay.Id; StartTime=$relay.StartTime.ToUniversalTime().ToString('o')
            Path=$relay.Path; RelayScript=$relayPath; TunnelExe=$tunnelPath
        }
        $record | ConvertTo-Json | Set-Content -LiteralPath $recordPath -Encoding UTF8
        $recordWritten = $true
        $helper = [pscustomobject]@{ Process=$relay; Role='relay'; Record=$record }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while ($timer.Elapsed.TotalSeconds -lt 40) {
            if ($relay.HasExited) { throw 'Browser relay exited. See browser/runtime/relay-error.log.' }
            if (Test-WandRelayReady $helper $selectedLan.Address $tunnelMode $TunnelProtocol $tunnelPath $pairingOrigin) { return }
            Start-Sleep -Milliseconds 200
        }
        throw 'Browser relay is not responding. See browser/runtime/relay-error.log.'
    } catch {
        # Only the process we just created. Its Windows job closes any live tunnel on exit.
        if (-not $relay.HasExited) { $relay.Kill(); $null = $relay.WaitForExit(5000) }
        if ($recordWritten -and $relay.HasExited) { Remove-Item -LiteralPath $recordPath }
        throw
    }
}

$lock = Enter-WandServiceLock
try {
    $reuseGame = $false
    if (-not $NoLaunch) {
        $owners = @(Get-NetUDPEndpoint -LocalPort 5005 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty OwningProcess -Unique)
        foreach ($ownerId in $owners) {
            $owner = Get-Process -Id $ownerId -ErrorAction SilentlyContinue
            if ($owner -and $owner.Path -eq $gamePath) { $reuseGame = $true }
            else { throw 'UDP 5005 is already used by another game/editor. Close it, or run browser/start.ps1 -NoLaunch to use a Unity scene already in Play mode.' }
        }
    }
    $helper = Get-WandRecordedHelpers $PSScriptRoot | Where-Object Role -eq 'relay' | Select-Object -First 1
    $reuseRelay = Test-WandRelayReady $helper $selectedLan.Address $tunnelMode $TunnelProtocol $tunnelPath $pairingOrigin
    if ($reuseRelay) {
        # Static pages update on disk; Python registers its routes only at startup.
        $battle = Invoke-RestMethod 'http://127.0.0.1:8766/battle/status' -MaximumRedirection 0 -TimeoutSec 2 -ErrorAction Stop
        $needsUpgrade = -not $battle.desktopReturn
        try {
            $null = Invoke-WebRequest 'http://127.0.0.1:8766/history' -Method Head -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 2 -ErrorAction Stop
        } catch {
            if ([int]$_.Exception.Response.StatusCode -eq 404) { $needsUpgrade = $true }
        }
        if ($needsUpgrade) {
            $info = Invoke-RestMethod 'http://127.0.0.1:8766/info' -MaximumRedirection 0 -TimeoutSec 2 -ErrorAction Stop
            $paired = $info.players.P1.rtc.dataChannel -eq 'open' -or $info.players.P2.rtc.dataChannel -eq 'open'
            $reuseRelay = $battle.running -or $paired
            if ($reuseRelay) { Write-Output '本轮或手机连接仍在使用旧服务。退出游戏后再次启动，即可在原网页返回主菜单。' }
            else { Write-Output '正在更新本机战绩和网页返回服务。' }
        }
    }
    if ($reuseRelay) {
        Write-Output '已复用本项目正在运行的连接服务。'
    } else {
        Stop-WandRecordedHelpers $PSScriptRoot
        if (Get-NetTCPConnection -LocalPort 8766 -State Listen -ErrorAction SilentlyContinue) {
            throw 'TCP 8766 is occupied by another process. Close that instance before starting.'
        }
        if (Get-NetUDPEndpoint -LocalPort 8767 -ErrorAction SilentlyContinue) {
            throw 'UDP 8767 is occupied by another process. Close that instance before starting.'
        }
        Start-WandRelay
    }
    if ($NoTunnel) { Write-Output '本次仅启动本地服务，手机扫码入口已关闭。' }
    elseif ($tunnelMode -eq 'hosted') { Write-Output "固定域名配对：$pairingOrigin 。请扫描电脑配对页上当前房间的二维码。" }
    else { Write-Output '手机扫码入口由后台维护，可在电脑配对页查看连接状态。' }
    Write-Output "LAN motion only: $($selectedLan.Address) on $($selectedLan.Interface)."
    Write-Output 'Desktop menu: http://127.0.0.1:8766/'
    Write-Output 'Pairing page: http://127.0.0.1:8766/pair (P1 / P2)'
    if (-not $NoLaunch -and -not $reuseGame) {
        if ($Editor) { Start-Process -FilePath $unityPath -ArgumentList @('-projectPath',('"'+(Join-Path $projectRoot 'Unity_Project_MusicGame')+'"')) }
        else { Start-Process -FilePath $gamePath -WorkingDirectory (Split-Path $gamePath) -ArgumentList @('-screen-fullscreen','0','-screen-width','1280','-screen-height','720') }
    }
    if (-not $NoBrowser) { Start-Process 'http://127.0.0.1:8766/' }
} finally {
    $lock.ReleaseMutex()
    $lock.Dispose()
}
