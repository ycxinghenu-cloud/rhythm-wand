$ErrorActionPreference = 'Stop'
$out = 'D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan.mpp'
$backup = 'D:\Working\works\Homework\MusicGame\docs\project-plan-before-mpp.xml'
$xml = 'D:\Working\works\Homework\MusicGame\docs\project-plan.xml'
if (Test-Path $xml) { Copy-Item -LiteralPath $xml -Destination $backup -Force }

$ms = New-Object -ComObject MSProject.Application
$ms.Visible = $false
$proj = $ms.Projects.Add()
# ProjectStart is read-only in the COM object; explicit task start/constraint
# dates below establish the project start while Project calculates successors.

$tasks = @(
  @{n='项目启动与课程文档'; summary=$true},
  @{n='需求、评分项映射与范围冻结'; d='5d'; p=''; cat='管理'},
  @{n='技术方案与风险清单'; d='7d'; p='2'; cat='管理'},
  @{n='第一次提交：项目开发计划（第4周课前）'; d='0d'; p=''; cat='里程碑'; date='2026-10-11'},
  @{n='核心原型'; summary=$true},
  @{n='网关与房间/双玩家协议'; d='10d'; p='2'; cat='通信'},
  @{n='Android 传感器采集与权限'; d='10d'; p='2'; cat='Android'},
  @{n='Unity 柱体与姿态映射'; d='15d'; p='2'; cat='Unity'},
  @{n='位移估计、半球约束与校准'; d='8d'; p='7'; cat='Unity'},
  @{n='单人可玩闭环'; d='2d'; p='3,5,6,7'; cat='功能'},
  @{n='第二次提交：需求规格说明书（第7周课前）'; d='0d'; p=''; cat='里程碑'; date='2026-11-01'},
  @{n='游戏功能与内容'; summary=$true},
  @{n='双人同屏输入与状态机'; d='15d'; p='5,7'; cat='双人'},
  @{n='音乐节拍、方向指令与判定'; d='15d'; p='9'; cat='音游'},
  @{n='连击、得分与失败反馈'; d='8d'; p='13'; cat='音游'},
  @{n='基础美术、UI、音效'; d='25d'; p='3'; cat='内容'},
  @{n='第三次提交：软件设计文档（第9周课前）'; d='0d'; p=''; cat='里程碑'; date='2026-11-15'},
  @{n='集成、测试与交付'; summary=$true},
  @{n='全链路集成与性能优化'; d='10d'; p='12,14,15'; cat='集成'},
  @{n='网络、设备兼容与安全测试'; d='8d'; p='18'; cat='测试'},
  @{n='缺陷修复与发布候选版'; d='5d'; p='19'; cat='测试'},
  @{n='项目报告、用户手册、演示材料'; d='10d'; p='18'; cat='文档'},
  @{n='第四次提交：开发成果与测试交付包（第12周课前）'; d='0d'; p='21,22'; cat='里程碑'; date='2026-12-06'},
  @{n='第五次提交：过程文档（考试前一天，考试日期待确认）'; d='0d'; p='23'; cat='里程碑'; date='2026-12-05'},
  @{n='最终演示与归档'; d='0d'; p='24'; cat='里程碑'; date='2026-12-06'}
)

$idMap = @{}
foreach ($item in $tasks) {
  $t = $proj.Tasks.Add($item.n)
  $idMap[$item.n] = $t.ID
  if ($item.summary) { $t.OutlineIndent() } else {
    $t.Duration = if ($item.d) { $item.d } else { '0d' }
    if ($item.cat) { $t.Text1 = $item.cat }
    if ($item.date) { $t.Deadline = [datetime]($item.date + ' 18:00') }
  }
}

# Indent tasks below their section headings to form summary groups.
$section = $null
foreach ($t in $proj.Tasks) {
  if ($t.Name -in @('项目启动与课程文档','核心原型','游戏功能与内容','集成、测试与交付')) { $section = $t; continue }
  if ($section -ne $null -and $t.OutlineLevel -eq 1) { $t.OutlineIndent() }
}

# Apply dependencies after all tasks exist; Project then computes dates from predecessors.
$predNames = @{
  '技术方案与风险清单'=@('需求、评分项映射与范围冻结')
  '网关与房间/双玩家协议'=@('需求、评分项映射与范围冻结')
  'Android 传感器采集与权限'=@('需求、评分项映射与范围冻结')
  'Unity 柱体与姿态映射'=@('需求、评分项映射与范围冻结')
  '位移估计、半球约束与校准'=@('Unity 柱体与姿态映射')
  '单人可玩闭环'=@('技术方案与风险清单','网关与房间/双玩家协议','Android 传感器采集与权限','位移估计、半球约束与校准')
  '双人同屏输入与状态机'=@('网关与房间/双玩家协议','Unity 柱体与姿态映射')
  '音乐节拍、方向指令与判定'=@('单人可玩闭环')
  '连击、得分与失败反馈'=@('音乐节拍、方向指令与判定')
  '基础美术、UI、音效'=@('技术方案与风险清单')
  '全链路集成与性能优化'=@('双人同屏输入与状态机','连击、得分与失败反馈','基础美术、UI、音效')
  '网络、设备兼容与安全测试'=@('全链路集成与性能优化')
  '缺陷修复与发布候选版'=@('网络、设备兼容与安全测试')
  '项目报告、用户手册、演示材料'=@('全链路集成与性能优化')
  '第四次提交：开发成果与测试交付包（第12周课前）'=@('缺陷修复与发布候选版','项目报告、用户手册、演示材料')
  '第五次提交：过程文档（考试前一天，考试日期待确认）'=@('第四次提交：开发成果与测试交付包（第12周课前）')
  '最终演示与归档'=@('第五次提交：过程文档（考试前一天，考试日期待确认）')
}
foreach ($name in $predNames.Keys) {
  $t = $proj.Tasks | Where-Object { $_.Name -eq $name } | Select-Object -First 1
  $ids = @($predNames[$name] | ForEach-Object { ($proj.Tasks | Where-Object { $_.Name -eq $_ } ) })
  $pid = @()
  foreach ($pn in $predNames[$name]) { $pid += (($proj.Tasks | Where-Object { $_.Name -eq $pn } | Select-Object -First 1).ID) }
  if ($pid.Count -gt 0) { $t.Predecessors = ($pid -join ',') }
}

# Keep the first three course-submission milestones as date checkpoints rather than driving tasks.
foreach ($pair in @(
  @('第一次提交：项目开发计划（第4周课前）','2026-10-11'),
  @('第二次提交：需求规格说明书（第7周课前）','2026-11-01'),
  @('第三次提交：软件设计文档（第9周课前）','2026-11-15')
)) {
  $t = $proj.Tasks | Where-Object { $_.Name -eq $pair[0] } | Select-Object -First 1
  $t.ConstraintType = 7
  $t.ConstraintDate = [datetime]($pair[1] + ' 18:00')
}

$proj.Application.ViewApply('Gantt Chart')
$proj.Application.TableApply('Entry')
$proj.Application.FileSaveAs($out, 20)
$proj.Application.FileClose(0)
$ms.Quit()
Write-Output "CREATED $out"
