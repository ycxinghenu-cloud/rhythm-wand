Option Explicit
Dim app, prj, ok
On Error Resume Next
Set app = CreateObject("MSProject.Application")
app.Visible = False
ok = app.FileOpen("D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-OPTIMIZED.mpp")
WScript.Echo "OPEN=" & ok & " ERR=" & Err.Number & " " & Err.Description
Err.Clear
Set prj = app.ActiveProject
If prj Is Nothing Then
  WScript.Echo "ACTIVE=NULL"
Else
  WScript.Echo "TASKS=" & prj.Tasks.Count & " RES=" & prj.Resources.Count
End If
app.Quit
