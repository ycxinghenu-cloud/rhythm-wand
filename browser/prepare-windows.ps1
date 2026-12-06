param([switch]$SkipGame)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$bundle = Join-Path $root 'windows-x64'
$manifest = Get-Content -Raw -LiteralPath (Join-Path $bundle 'manifest.json') | ConvertFrom-Json
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Install-Component($spec, [string]$relative, [string]$entry) {
    $target = Join-Path $root $relative
    $marker = Join-Path $target '.wand-bundle'
    if (Test-Path -LiteralPath (Join-Path $target $entry) -PathType Leaf) {
        if ((Test-Path -LiteralPath $marker) -and (Get-Content -Raw -LiteralPath $marker).Trim() -ne $spec.sha256) {
            throw "The bundled version of $relative has changed. Extract the new download into a fresh folder."
        }
        return
    }
    if (Test-Path -LiteralPath $target) {
        throw "Incomplete component in $relative. Extract the full download into a fresh folder."
    }
    $parent = Split-Path $target -Parent
    [void][IO.Directory]::CreateDirectory($parent)
    $stage = Join-Path $parent ('.wand-install-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($stage)
    try {
        Write-Host "Preparing $relative ..."
        $archive = Join-Path $stage 'component.zip'
        $output = [IO.File]::Create($archive)
        try {
            foreach ($part in $spec.parts) {
                $inputFile = [IO.File]::OpenRead((Join-Path $bundle $part))
                try { $inputFile.CopyTo($output) } finally { $inputFile.Dispose() }
            }
        } finally { $output.Dispose() }
        $hasher = [Security.Cryptography.SHA256]::Create()
        $stream = [IO.File]::OpenRead($archive)
        try { $digest = [BitConverter]::ToString($hasher.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose(); $hasher.Dispose() }
        if ($digest -ne $spec.sha256) {
            throw "Checksum failed for $relative. Download the complete ZIP again."
        }
        $payload = Join-Path $stage 'payload'
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $payload)
        if (-not (Test-Path -LiteralPath (Join-Path $payload $entry) -PathType Leaf)) {
            throw "Missing $entry in $relative."
        }
        [IO.File]::WriteAllText((Join-Path $payload '.wand-bundle'), $spec.sha256)
        try { [IO.Directory]::Move($payload, $target) }
        catch {
            if (-not (Test-Path -LiteralPath $marker) -or (Get-Content -Raw -LiteralPath $marker).Trim() -ne $spec.sha256) { throw }
        }
    } finally {
        $stagePath = (Resolve-Path -LiteralPath $stage).Path
        if ([IO.Path]::GetDirectoryName($stagePath) -eq (Resolve-Path -LiteralPath $parent).Path -and [IO.Path]::GetFileName($stagePath) -match '^\.wand-install-[a-f0-9]{32}$') {
            Remove-Item -LiteralPath $stagePath -Recurse -Force
        }
    }
}
Install-Component $manifest.python 'runtime\python' 'python.exe'
Install-Component $manifest.vendor 'browser\vendor' 'aiortc\__init__.py'
if (-not $SkipGame) { Install-Component $manifest.game 'Build\BrowserControl' 'RhythmWand.exe' }
