On Error Resume Next
Set app = GetObject(, "MSProject.Application")
If Err.Number <> 0 Then WScript.Quit 2
Set prj = app.ActiveProject
WScript.Echo "TASKS=" & prj.Tasks.Count
For Each t In prj.Tasks
  If t.ID > 0 And t.ID <= 8 Then WScript.Echo t.ID & "|" & t.Name & "|" & t.Start & "|" & t.Finish
Next
WScript.Echo "WINDOWS=" & app.Windows.Count
