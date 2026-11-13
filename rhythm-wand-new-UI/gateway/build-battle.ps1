param([string]$UnityPath = $env:UNITY_EDITOR_PATH)
$ErrorActionPreference = 'Stop'
if (-not $UnityPath) { $UnityPath = 'C:/Program Files/Unity/Hub/Editor/6000.3.24f1/Editor/Unity.exe' }
if (-not (Test-Path -LiteralPath $UnityPath)) { throw 'Set UNITY_EDITOR_PATH to the Unity 6000.3.24f1 Editor executable.' }
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../PVE_Scene_Prototype'))
if (-not (Test-Path -LiteralPath (Join-Path $projectPath 'Assets'))) { throw 'Place PVE_Scene_Prototype beside rhythm-wand-new-UI.' }
$logPath = Join-Path $projectPath 'Logs/PVE_WindowsBuild.log'
New-Item -ItemType Directory -Force -Path (Split-Path $logPath) | Out-Null
$buildArguments = @('-batchmode', '-quit', '-projectPath', ('"' + $projectPath + '"'), '-executeMethod', 'PveEnvironment.Editor.PveStandaloneBuild.Build', '-logFile', ('"' + $logPath + '"'))
$buildProcess = Start-Process -FilePath $UnityPath -ArgumentList $buildArguments -WindowStyle Hidden -PassThru -Wait
if ($buildProcess.ExitCode -ne 0 -or -not (Select-String -LiteralPath $logPath -Pattern 'PVE_WINDOWS_BUILD_SUCCEEDED' -Quiet)) { throw "Build failed. See $logPath" }
Write-Output ('Battle ready: ' + (Join-Path $projectPath 'Builds/Windows/PVEBattle.exe'))
