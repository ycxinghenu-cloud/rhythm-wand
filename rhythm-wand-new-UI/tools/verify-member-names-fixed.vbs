Option Explicit
Dim app, prj, i, r, t, stm, s
Set app = CreateObject("MSProject.Application")
app.Visible = False
app.FileOpen "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED-NAMES-FIXED.mpp"
Set prj = app.ActiveProject
If prj Is Nothing Then Set prj = app.Projects.Item(1)
s = "RESOURCES=" & prj.Resources.Count & vbCrLf
For i = 1 To prj.Resources.Count
  Set r = prj.Resources.Item(i)
  s = s & "R" & i & "=" & r.Name & vbCrLf
Next
s = s & "TASKS=" & prj.Tasks.Count & vbCrLf
For Each t In prj.Tasks
  If Not t Is Nothing Then
    If Len(t.ResourceNames) > 0 Then s = s & "T" & t.ID & "=" & t.ResourceNames & vbCrLf
  End If
Next
Set stm = CreateObject("ADODB.Stream")
stm.Type = 2
stm.Charset = "utf-8"
stm.Open
stm.WriteText s
stm.SaveToFile "D:\Working\works\Homework\MusicGame\tools\member-names-fixed-verify.txt", 2
stm.Close
app.Quit
