Option Explicit
Dim app, prj, i, r, stm, s
Set app = CreateObject("MSProject.Application")
app.Visible = False
app.FileOpen "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED.mpp"
Set prj = app.ActiveProject
If prj Is Nothing Then Set prj = app.Projects.Item(1)
s = ""
For i = 1 To prj.Resources.Count
  Set r = prj.Resources.Item(i)
  s = s & i & "|" & r.Name & vbCrLf
Next
Set stm = CreateObject("ADODB.Stream")
stm.Type = 2
stm.Charset = "utf-8"
stm.Open
stm.WriteText s
stm.SaveToFile "D:\Working\works\Homework\MusicGame\tools\project-resources-utf8.txt", 2
stm.Close
app.Quit
