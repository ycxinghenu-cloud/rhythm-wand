$ErrorActionPreference = 'Stop'
$path = 'D:\Working\works\Homework\MusicGame\docs\project-plan.xml'
[xml]$doc = Get-Content -Raw -LiteralPath $path
$ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
$ns.AddNamespace('p','http://schemas.microsoft.com/project')
$tasks = $doc.SelectNodes('//p:Tasks/p:Task',$ns)
foreach ($task in $tasks) {
  $manual = $task.SelectSingleNode('p:IsManual',$ns)
  if ($null -eq $manual) { $manual = $doc.CreateElement('IsManual',$ns.LookupNamespace('p')); [void]$task.AppendChild($manual) }
  $manual.InnerText = '0'
  $mode = $task.SelectSingleNode('p:Mode',$ns)
  if ($null -eq $mode) { $mode = $doc.CreateElement('Mode',$ns.LookupNamespace('p')); [void]$task.AppendChild($mode) }
  $mode.InnerText = '1'
  $type = $task.SelectSingleNode('p:Type',$ns)
  if ($null -eq $type) { $type = $doc.CreateElement('Type',$ns.LookupNamespace('p')); [void]$task.AppendChild($type) }
  $type.InnerText = '1'
}
$schedule = $doc.SelectSingleNode('//p:ScheduleFromStart',$ns)
if ($null -eq $schedule) { $schedule = $doc.CreateElement('ScheduleFromStart',$ns.LookupNamespace('p')); [void]$doc.Project.AppendChild($schedule) }
$schedule.InnerText = '1'
$critical = $doc.SelectSingleNode('//p:MultipleCriticalPaths',$ns)
if ($null -eq $critical) { $critical = $doc.CreateElement('MultipleCriticalPaths',$ns.LookupNamespace('p')); [void]$doc.Project.AppendChild($critical) }
$critical.InnerText = '1'
$settings = New-Object System.Xml.XmlWriterSettings
$settings.Indent = $true
$settings.Encoding = New-Object System.Text.UTF8Encoding($false)
$writer = [System.Xml.XmlWriter]::Create($path,$settings)
$doc.Save($writer)
$writer.Close()
Write-Output "FIXED $path ($($tasks.Count) tasks)"
