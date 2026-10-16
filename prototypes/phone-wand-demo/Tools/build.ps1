$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'network.ps1')
$projectRoot = Split-Path $PSScriptRoot -Parent
$editor = Get-WandUnityEditor
$logDirectory = Join-Path $projectRoot 'Logs'
New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
$logPath = Join-Path $logDirectory 'build-windows.log'
Write-Output 'Close this project in Unity before building. Import and build may take several minutes.'
$arguments = @('-batchmode','-nographics','-quit','-projectPath',('"'+$projectRoot+'"'),'-executeMethod','GyroProjectSetup.BuildWindows','-logFile',('"'+$logPath+'"'))
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
# Wait for the editor itself, not its long-lived licensing helper processes.
$process.WaitForExit()
$process.Refresh()
if ($process.ExitCode -ne 0 -or -not (Select-String -LiteralPath $logPath -Pattern 'GYRO_BUILD_PASS' -Quiet)) {
    throw "Unity build failed. Read $logPath"
}
Write-Output "Build passed: $projectRoot\Build\PhoneGyro.exe"
