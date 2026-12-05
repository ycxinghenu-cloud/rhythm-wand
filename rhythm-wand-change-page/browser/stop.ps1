$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'network.ps1')
$lock = Enter-WandServiceLock
try { Stop-WandRecordedHelpers $PSScriptRoot }
finally { $lock.ReleaseMutex(); $lock.Dispose() }
