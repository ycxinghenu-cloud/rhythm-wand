Option Explicit
On Error GoTo 0

Dim app, prj, i, r, names, outPath
Set app = CreateObject("MSProject.Application")
app.Visible = False

app.FileOpen "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED.mpp"
Set prj = app.ActiveProject
If prj Is Nothing Then Set prj = app.Projects.Item(1)
If prj Is Nothing Then WScript.Quit 2

' Unicode code points from the uploaded development plan:
' 应忱序、刘斯诺、赵宇翔、薛自玉、李玥璇
names = Array(ChrW(24212) & ChrW(24561) & ChrW(24207), _
              ChrW(21016) & ChrW(26031) & ChrW(35834), _
              ChrW(36213) & ChrW(23431) & ChrW(32724), _
              ChrW(34203) & ChrW(33258) & ChrW(29577), _
              ChrW(26446) & ChrW(29605) & ChrW(29831))

For i = 1 To 5
  Set r = prj.Resources.Item(i)
  r.Name = names(i - 1)
Next

outPath = "D:\Working\works\Homework\MusicGame\docs\MusicGame-ProjectPlan-FINAL-OPTIMIZED-NAMES-FIXED.mpp"
app.FileSaveAs outPath
app.FileCloseAll False
app.Quit
WScript.Echo "SAVED=" & outPath
