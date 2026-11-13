$ErrorActionPreference = 'Stop'
$path = $args[0]
$app = New-Object -ComObject MSProject.Application
$app.Visible = $false
[void]$app.FileOpen($path)
$prj = $app.ActiveProject
[ordered]@{Name=$prj.Name; Tasks=$prj.Tasks.Count; Resources=$prj.Resources.Count; View=$app.ActiveWindow.View.Name; Start="$($prj.ProjectStart)"; Finish="$($prj.ProjectFinish)"} | ConvertTo-Json
foreach ($t in $prj.Tasks) {
  if ($null -eq $t) { continue }
  [ordered]@{ID=$t.ID; Name=$t.Name; Manual=$t.Manual; Summary=$t.Summary; Start="$($t.Start)"; Finish="$($t.Finish)"; Work="$($t.Work)"; Pred=$t.Predecessors; Resource="$($t.ResourceNames)"; Percent=$t.PercentComplete} | ConvertTo-Json -Compress
}
$app.FileClose(0)
$app.Quit()
