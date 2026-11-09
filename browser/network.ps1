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
        return $env:WAND_CLOUDFLARED
    }
    $localTool = Join-Path $PSScriptRoot 'bin\cloudflared.exe'
    if (Test-Path -LiteralPath $localTool -PathType Leaf) { return $localTool }
    $command = Get-Command cloudflared -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    throw 'cloudflared.exe missing. Download the official Windows amd64 build into browser/bin/cloudflared.exe. See README.md.'
}

function Get-WandTunnelAddress([string]$LogText) {
    # Quick Tunnel prints its public URL in a boxed success message.
    # Never extract URLs from errors such as https://api.trycloudflare.com/tunnel.
    foreach ($line in ($LogText -split '\r?\n')) {
        if ($line -match '\|\s*(https://(?!api\.)[a-z0-9-]+\.trycloudflare\.com)\s*\|') {
            return $Matches[1]
        }
    }
    return $null
}
