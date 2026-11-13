Option Explicit
Dim app, prj, t, stm, s, path, label
Set app = CreateObject("MSProject.Application")
app.Visible = False
For Each path In Array("D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED.mpp", "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED-NAMES-FIXED.mpp")
  app.FileOpen path
  Set prj = app.ActiveProject
  If prj Is Nothing Then Set prj = app.Projects.Item(1)
  If InStr(path, "NAMES-FIXED") > 0 Then label = "fixed" Else label = "original"
  s = "[" & label & "]" & vbCrLf
  For Each t In prj.Tasks
    If Not t Is Nothing Then
      s = s & t.ID & "|" & t.Name & "|" & t.Start & "|" & t.Finish & "|" & t.Work & "|" & t.Predecessors & "|" & t.PercentComplete & vbCrLf
    End If
  Next
  Set stm = CreateObject("ADODB.Stream")
  stm.Type = 2
  stm.Charset = "utf-8"
  stm.Open
  stm.WriteText s
  stm.SaveToFile "D:\Working\works\Homework\MusicGame\tools\project-structure-" & label & ".txt", 2
  stm.Close
  app.FileCloseAll False
Next
app.Quit
