function Get-WandLanAddress([string]$RequestedAddress) {
    $physical = @(Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | Select-Object -ExpandProperty ifIndex)
    $candidates = @(Get-NetIPConfiguration | Where-Object {
        $_.InterfaceIndex -in $physical -and $_.IPv4DefaultGateway -and $_.IPv4Address
    } | ForEach-Object {
        foreach ($address in $_.IPv4Address) {
            if ($address.IPAddress -match '^(10\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.)') {
                [pscustomobject]@{ Address=$address.IPAddress; Interface=$_.InterfaceAlias; Priority=($(if ($address.IPAddress -like '172.20.10.*') {0} else {1})) }
            }
        }
    })
    if ($RequestedAddress) {
        $selected = $candidates | Where-Object Address -eq $RequestedAddress | Select-Object -First 1
        if (-not $selected) { throw 'Requested LAN address is not assigned to a connected physical adapter with a gateway.' }
        return $selected
    }
    $selected = $candidates | Sort-Object Priority | Select-Object -First 1
    if (-not $selected) { throw 'No physical LAN connection. Connect this computer to the phone hotspot, then retry.' }
    return $selected
}

function Get-WandPython {
    $portable = Join-Path (Split-Path $PSScriptRoot -Parent) 'runtime\python\python.exe'
    if (Test-Path -LiteralPath $portable -PathType Leaf) { return $portable }
    if (Test-Path -LiteralPath (Join-Path (Split-Path $PSScriptRoot -Parent) 'release.json')) {
        throw 'The bundled Python runtime is missing. Extract the complete playable ZIP into a writable folder.'
    }
    if ($env:WAND_PYTHON) {
        if (-not (Test-Path -LiteralPath $env:WAND_PYTHON -PathType Leaf)) { throw 'WAND_PYTHON must point to an existing python.exe.' }
        return $env:WAND_PYTHON
    }
    $bundled = Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe'
    if (Test-Path $bundled) { return $bundled }
    $pythonCommand = Get-Command python -ErrorAction SilentlyContinue
    if ($pythonCommand -and $pythonCommand.Source -notlike '*\WindowsApps\*') { return $pythonCommand.Source }
    throw 'Python not found. Install Python 3.12 x64 with Add python.exe to PATH, or set WAND_PYTHON. See README.md.'
}

function Get-WandUnityEditor {
    $projectRoot = Join-Path (Split-Path $PSScriptRoot -Parent) 'Unity_Project_MusicGame'
    $versionText = Get-Content -LiteralPath (Join-Path $projectRoot 'ProjectSettings\ProjectVersion.txt') -Raw
    if ($versionText -notmatch '(?m)^m_EditorVersion:\s*(\S+)') { throw 'ProjectVersion.txt is invalid.' }
    $version = $Matches[1]
    $editor = if ($env:WAND_UNITY_EDITOR) { $env:WAND_UNITY_EDITOR } else { Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe" }
    if (-not (Test-Path -LiteralPath $editor -PathType Leaf)) { throw "Unity $version not found. Install it through Unity Hub, or set WAND_UNITY_EDITOR to its Unity.exe." }
    $actualVersion = (Get-Item -LiteralPath $editor).VersionInfo.ProductVersion
    if ($actualVersion -notlike "$version*") { throw "This project requires Unity $version, but selected editor is $actualVersion." }
    return $editor
}

function Get-WandTunnel {
    if ($env:WAND_CLOUDFLARED) {
        if (-not (Test-Path -LiteralPath $env:WAND_CLOUDFLARED -PathType Leaf)) { throw 'WAND_CLOUDFLARED must point to an existing cloudflared.exe.' }
        return (Get-Item -LiteralPath $env:WAND_CLOUDFLARED).FullName
    }
    $localTool = Join-Path $PSScriptRoot 'bin\cloudflared.exe'
    if (Test-Path -LiteralPath $localTool -PathType Leaf) { return $localTool }
    $command = Get-Command cloudflared -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    throw 'cloudflared.exe missing. Download the official Windows amd64 build into browser/bin/cloudflared.exe. See README.md.'
}

function Enter-WandServiceLock {
    # All project copies share these ports. Serialize starts and stops per Windows session.
    $lock = New-Object System.Threading.Mutex($false, 'Local\RhythmWand.Browser.8766')
    try {
        try { $acquired = $lock.WaitOne(120000) }
        catch [System.Threading.AbandonedMutexException] { $acquired = $true }
        if (-not $acquired) { throw '另一项试玩启动或停止操作仍在执行，请稍后再试。' }
        return $lock
    } catch { $lock.Dispose(); throw }
}

function Get-WandRecordedHelpers([string]$BrowserDir) {
    $recordPath = Join-Path $BrowserDir 'runtime\processes.json'
    if (-not (Test-Path -LiteralPath $recordPath)) { return }
    $relayPath = Join-Path $BrowserDir 'relay.py'
    $records = @(Get-Content -LiteralPath $recordPath -Raw -Encoding UTF8 | ConvertFrom-Json)
    $legacy = @()
    $legacyLauncher = $null
    foreach ($record in $records) {
        $proc = Get-Process -Id $record.Id -ErrorAction SilentlyContinue
        if (-not $proc -or $proc.Path -ne $record.Path -or
            $proc.StartTime.ToUniversalTime().Ticks -ne ([datetime]$record.StartTime).ToUniversalTime().Ticks) { continue }
        if ($record.RelayScript) {
            # A copied runtime directory can point to a still-running process in the original project.
            if ($record.RelayScript -eq $relayPath) {
                [pscustomobject]@{ Process=$proc; Role='relay'; Record=$record }
            }
            continue
        }
        # Old records have no project path. Verify the live command before migrating them.
        $details = Get-CimInstance Win32_Process -Filter "ProcessId=$($proc.Id)" -ErrorAction SilentlyContinue
        if ($details.CommandLine -match ('(?:^|\s)"?' + [regex]::Escape($relayPath) + '"?(?=\s|$)')) {
            $legacyLauncher = $details.ParentProcessId
            [pscustomobject]@{ Process=$proc; Role='relay'; Record=$record }
        }
        elseif ($details.CommandLine -match '\btunnel\s+--url\s+"?http://127\.0\.0\.1:8766"?(?=\s|$)') {
            $legacy += [pscustomobject]@{ Process=$proc; Role='tunnel'; Record=$record; Parent=$details.ParentProcessId }
        }
    }
    foreach ($helper in $legacy) {
        if ($helper.Process.Path -eq (Join-Path $BrowserDir 'bin\cloudflared.exe') -or
            ($legacyLauncher -and $helper.Parent -eq $legacyLauncher)) { $helper }
    }
}

function Test-WandRelayReady($Helper, [string]$LanAddress, [string]$Mode, [string]$Protocol, [string]$TunnelExe, [string]$PairingOrigin) {
    if (-not $Helper -or $Helper.Role -ne 'relay' -or $Helper.Process.HasExited -or
        -not $Helper.Record.RelayScript -or [string]$Helper.Record.TunnelExe -ne $TunnelExe) { return $false }
    try {
        $info = Invoke-RestMethod 'http://127.0.0.1:8766/info' -MaximumRedirection 0 -TimeoutSec 1 -ErrorAction Stop
        return ($info.relayPid -eq $Helper.Process.Id -and $info.lanAddress -eq $LanAddress -and
                $info.tunnel.mode -eq $Mode -and ($Mode -ne 'quick' -or $info.tunnel.protocol -eq $Protocol) -and
                ($Mode -ne 'hosted' -or $info.tunnel.baseUrl -eq $PairingOrigin))
    } catch { return $false }
}

function Stop-WandRecordedHelpers([string]$BrowserDir) {
    $helpers = @(Get-WandRecordedHelpers $BrowserDir)
    foreach ($helper in $helpers) {
        $proc = $helper.Process
        if ($proc.HasExited) { continue }
        if ($helper.Role -eq 'relay' -and $helper.Record.RelayScript) {
            $keyPath = Join-Path $BrowserDir 'runtime\relay-stop.key'
            $listener = Get-NetTCPConnection -LocalPort 8766 -State Listen -ErrorAction SilentlyContinue
            if ($proc.Id -in @($listener.OwningProcess) -and (Test-Path -LiteralPath $keyPath)) {
                try {
                    $key = (Get-Content -LiteralPath $keyPath -Raw).Trim()
                    $null = Invoke-RestMethod 'http://127.0.0.1:8766/runtime/stop' -Method Post -Headers @{'X-Wand-Stop-Key'=$key} -TimeoutSec 2 -MaximumRedirection 0 -ErrorAction Stop
                    $null = $proc.WaitForExit(6000)
                } catch { Write-Verbose 'Relay did not acknowledge graceful shutdown.' }
            }
        }
        if (-not $proc.HasExited) {
            # The new relay owns cloudflared in a Windows kill-on-close job; old tunnels have separate records.
            try { $proc.Kill() } catch { if (-not $proc.HasExited) { throw } }
            if (-not $proc.WaitForExit(5000)) { throw "未能停止本项目的连接进程 $($proc.Id)。" }
        }
        Write-Output "已停止本项目的连接进程 $($proc.Id)。"
    }
    if ($helpers.Count -gt 0) {
        Remove-Item -LiteralPath (Join-Path $BrowserDir 'runtime\processes.json')
    }
}
