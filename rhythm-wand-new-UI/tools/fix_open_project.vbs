On Error Resume Next
Set app = GetObject(, "MSProject.Application")
If Err.Number <> 0 Then
  WScript.Echo "NO_PROJECT_INSTANCE " & Err.Description
  WScript.Quit 2
End If
On Error GoTo 0
Set prj = app.ActiveProject
WScript.Echo "TASKS=" & prj.Tasks.Count
On Error Resume Next
viewName = ChrW(29976) & ChrW(29345) & ChrW(22294)
app.ViewApply viewName
If Err.Number <> 0 Then
  Err.Clear
  app.ViewApply "Gantt Chart"
End If
Err.Clear
app.ActiveWindow.View.ZoomToProject
Err.Clear
app.FileSaveAs "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FIXED.mpp"
If Err.Number <> 0 Then
  WScript.Echo "SAVE_ERROR " & Err.Description
Else
  WScript.Echo "SAVED"
End If
