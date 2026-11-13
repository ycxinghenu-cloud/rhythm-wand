On Error Resume Next
Set app = GetObject(, "MSProject.Application")
If Err.Number <> 0 Then WScript.Quit 2
Set prj = app.ActiveProject
Dim starts, durations
starts = Array("2026/09/21","2026/09/24","2026/09/28","2026/09/28","2026/09/28","2026/10/12","2026/10/22","2026/10/19","2026/10/26","2026/11/09","2026/10/19","2026/11/16","2026/11/23","2026/12/01","2026/11/23","2026/10/11","2026/11/01","2026/11/15","2026/12/06","2026/12/05","2026/12/06")
durations = Array("5d","7d","10d","10d","15d","8d","2d","15d","15d","8d","25d","10d","8d","5d","10d","0d","0d","0d","0d","0d","0d")
For Each t In prj.Tasks
  If t.ID > 0 And t.ID <= UBound(starts)+1 Then
    t.Manual = True
    t.Start = CDate(starts(t.ID-1) & " 09:00")
    t.Duration = durations(t.ID-1)
  End If
Next
viewName = ChrW(29976) & ChrW(29345) & ChrW(22294)
app.ViewApply viewName
If Err.Number <> 0 Then Err.Clear: app.ViewApply "Gantt Chart"
Err.Clear
app.ActiveWindow.View.ZoomToProject
Err.Clear
app.FileSaveAs "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL.mpp"
If Err.Number = 0 Then WScript.Echo "SAVED TASKS=" & prj.Tasks.Count Else WScript.Echo "SAVE_ERROR " & Err.Description
