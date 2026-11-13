$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$app = [Runtime.InteropServices.Marshal]::GetActiveObject('MSProject.Application')
$app | Get-Member -Name FileSaveAs,ProjectSummaryInfo,TableEditEx,ZoomTimescale,TimescaleEdit,ViewApplyEx,GanttBarStyleEdit,GanttBarFormat,CustomFieldRename,TableApply,FileNew,CalculateProject | Format-List Name,Definition
$app.ActiveProject | Get-Member -Name Start,ProjectStart,ProjectFinish,Name,StatusDate | Format-List Name,Definition
