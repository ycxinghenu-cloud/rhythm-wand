param([string]$UnityPath = $env:UNITY_EDITOR_PATH)
$ErrorActionPreference = 'Stop'
if (-not $UnityPath) { $UnityPath = 'C:/Program Files/Unity/Hub/Editor/6000.3.24f1/Editor/Unity.exe' }
if (-not (Test-Path -LiteralPath $UnityPath)) { throw 'Set UNITY_EDITOR_PATH to the Unity 6000.3.24f1 Editor executable.' }
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../PVE_Scene_Prototype'))
if (-not (Test-Path -LiteralPath (Join-Path $projectPath 'Assets'))) { throw 'Place PVE_Scene_Prototype beside rhythm-wand-new-UI.' }
$logPath = Join-Path $projectPath 'Logs/PVE_WindowsBuild.log'
New-Item -ItemType Directory -Force -Path (Split-Path $logPath) | Out-Null
$scriptLockPath = Join-Path $projectPath 'Logs/PVE_WindowsBuild.lock'
try {
    $scriptLock = [IO.File]::Open($scriptLockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
} catch [IO.IOException] {
    throw 'Another build:battle command is running for this project. Wait for it to finish; do not start another build.'
}
try {
    # Unity holds this file while an editor or batch build owns the project.
    $unityLockPath = Join-Path $projectPath 'Temp/UnityLockfile'
    if (Test-Path -LiteralPath $unityLockPath) {
        try {
            $unityLock = [IO.File]::Open($unityLockPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
            $unityLock.Dispose()
        } catch [IO.IOException] {
            throw "Unity is already using this project. Wait for the existing build to finish, or close this project's Unity Editor before building. Existing log: $logPath"
        }
    }
    $buildArguments = @('-batchmode', '-quit', '-projectPath', ('"' + $projectPath + '"'), '-executeMethod', 'PveEnvironment.Editor.PveStandaloneBuild.Build', '-logFile', ('"' + $logPath + '"'))
    Write-Output "Building battle. First-time asset import can take several minutes. Please keep this terminal open. Log: $logPath"
    $buildProcess = Start-Process -FilePath $UnityPath -ArgumentList $buildArguments -WindowStyle Hidden -PassThru
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    while (-not $buildProcess.WaitForExit(15000)) {
        Write-Output ('Unity is still importing/building... {0}s elapsed (PID {1}).' -f [int]$elapsed.Elapsed.TotalSeconds, $buildProcess.Id)
    }
    $buildProcess.Refresh()
    $succeeded = (Test-Path -LiteralPath $logPath) -and (Select-String -LiteralPath $logPath -Pattern '^PVE_WINDOWS_BUILD_SUCCEEDED:' -Quiet)
    $executable = Join-Path $projectPath 'Builds/Windows/PVEBattle.exe'
    if ($buildProcess.ExitCode -ne 0 -or -not $succeeded -or -not (Test-Path -LiteralPath $executable)) {
        if (Test-Path -LiteralPath $logPath) {
            Get-Content -LiteralPath $logPath -Tail 25 | ForEach-Object { Write-Output $_ }
        }
        throw "Unity build failed (exit code $($buildProcess.ExitCode)). See $logPath"
    }
    Write-Output ('Battle ready: ' + $executable)
} finally {
    $scriptLock.Dispose()
}
