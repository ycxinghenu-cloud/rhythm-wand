$ErrorActionPreference = 'Stop'
try { $app = [Runtime.InteropServices.Marshal]::GetActiveObject('MSProject.Application') }
catch { $app = New-Object -ComObject MSProject.Application }
if ($app.Projects.Count -eq 0) {
    [void]$app.FileOpen('D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL.mpp')
}
$prj = $app.ActiveProject
[ordered]@{
    Version = $app.Version
    Name = $prj.Name
    Start = "$($prj.ProjectStart)"
    Finish = "$($prj.ProjectFinish)"
    Tasks = $prj.Tasks.Count
    Resources = $prj.Resources.Count
    View = $prj.CurrentView
} | ConvertTo-Json
foreach ($t in $prj.Tasks) {
    if ($null -eq $t) { continue }
    [ordered]@{ID=$t.ID; Name=$t.Name; Manual=$t.Manual; Start="$($t.Start)"; Finish="$($t.Finish)"; Duration=$t.Duration; Work=$t.Work; Pred=$t.Predecessors; Constraint=$t.ConstraintType; Summary=$t.Summary; Percent=$t.PercentComplete} | ConvertTo-Json -Compress
}
foreach ($v in $prj.Views) { Write-Output ('VIEW ' + $v.Name + ' TYPE ' + $v.Type) }
