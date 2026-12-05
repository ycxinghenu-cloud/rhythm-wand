$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'network.ps1')
$editor=Get-WandUnityEditor
$root=Split-Path $PSScriptRoot -Parent
$project=Join-Path $root 'Unity_Project_MusicGame'
$lockfile=Join-Path $project 'Temp\UnityLockfile'
if (Test-Path -LiteralPath $lockfile) {
    $unityProcesses=@(Get-Process -Name Unity -ErrorAction SilentlyContinue)
    if ($unityProcesses.Count -gt 0) {
        throw 'Close this project in Unity before building, or use the Editor Play button and start.ps1 -NoLaunch.'
    }
    Remove-Item -LiteralPath $lockfile -Force
}
$runtime=Join-Path $PSScriptRoot 'runtime'
New-Item -ItemType Directory -Force -Path $runtime | Out-Null
$process=Start-Process -FilePath $editor -ArgumentList @('-batchmode','-nographics','-quit','-projectPath',('"'+$project+'"'),'-executeMethod','MusicGame.MotionDemo.Editor.PveNotesBuild.Build','-logFile',('"'+(Join-Path $runtime 'unity-build.log')+'"')) -WindowStyle Hidden -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $root 'Build\BrowserControl\RhythmWand.exe'))) { throw 'Unity build failed. See browser/runtime/unity-build.log.' }
Write-Output 'Built: Build/BrowserControl/RhythmWand.exe'
