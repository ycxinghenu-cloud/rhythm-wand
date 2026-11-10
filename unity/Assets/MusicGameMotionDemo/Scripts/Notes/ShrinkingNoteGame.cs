using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Practice host only. Input mapping stays in BrowserWandController.</summary>
    public sealed class ShrinkingNoteGame : MonoBehaviour
    {
        private enum Session { Ready, Playing, Paused, Reconnecting, Countdown, Finished }
        private readonly NoteTimeline[] timelines = { new NoteTimeline(), new NoteTimeline() };
        private readonly IMotionGestureSource[] inputs = new IMotionGestureSource[2];
        private readonly Camera[] cameras = new Camera[2];
        private readonly RectTransform[] panels = new RectTransform[2];
        private readonly Dictionary<string,MagicNoteGraphic>[] views = {
            new Dictionary<string,MagicNoteGraphic>(),new Dictionary<string,MagicNoteGraphic>() };
        private readonly MagicNoteGraphic[] cursors = new MagicNoteGraphic[2];
        private readonly NoteInput[] frameInputs = new NoteInput[2];
        private readonly long[] castSequence = {-1,-1};
        private readonly int[] hits = new int[2], combos = new int[2];
        private readonly string[] lastResults = {"等待开始","等待开始"}, recoveryStamp = new string[2];
        private readonly bool[] recoveryRequired = new bool[2], recalibrated = new bool[2];
        private readonly bool[] awaitingRecoverySample = new bool[2];
        private readonly NoteStyle cursorStyle = new NoteStyle {
            targetColor = new Color(.65f,1,1), approachColor = new Color(.65f,1,1),
            showRunes = false, lineWidth = 1, approachScale = 1.1f };
        private Session state;
        private INoteClock clock;
        private NoteChart chart;
        private Font chineseFont, latinFont;
        private bool configured, mousePreview;
        private int playerCount = 1;
        private double recoveryDeadline, countdownEnd, finishAt;
        private string loadError = "";
        private Canvas canvas;
        private AudioSource musicSource;

        public event Action<NoteJudgement> NoteJudged;
        public bool ShowDiagnostics { get; private set; }
        public string ChartPath => Path.Combine(Application.streamingAssetsPath,"Notes","practice-notes.json");
        public double SongTime => clock?.SongTime ?? 0;

        public void Configure(IMotionGestureSource p1, Camera c1, IMotionGestureSource p2, Camera c2)
        {
            inputs[0]=p1; inputs[1]=p2; cameras[0]=c1; cameras[1]=c2;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // A larger starting window; users can subsequently resize or maximize it.
            float windowScale=Mathf.Min(1,Mathf.Min((Display.main.systemWidth-80)/1600f,(Display.main.systemHeight-100)/900f));
            if(windowScale>0) Screen.SetResolution(Mathf.RoundToInt(1600*windowScale),Mathf.RoundToInt(900*windowScale),FullScreenMode.Windowed);
#endif
            chineseFont=Font.CreateDynamicFontFromOSFont(new[]{"SimSun","Microsoft YaHei"},24);
            latinFont=Font.CreateDynamicFontFromOSFont("Times New Roman",24);
            var go=new GameObject("Shrinking Note Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            go.transform.SetParent(transform,false);
            canvas=go.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=120;
            var scaler=go.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=.5f;
            for(int p=0;p<2;p++)
            {
                var panel=new GameObject("P"+(p+1)+" Note Viewport",typeof(RectTransform),typeof(RectMask2D));
                panel.transform.SetParent(go.transform,false);panels[p]=panel.GetComponent<RectTransform>();
                panels[p].anchorMin=new Vector2(p*.5f,0);panels[p].anchorMax=new Vector2((p+1)*.5f,1);
                panels[p].offsetMin=panels[p].offsetMax=Vector2.zero;
                cursors[p]=CreateGraphic(p,"Wand Tip Cursor");
                int player=p; timelines[p].Judged+=r=>OnJudged(player,r);
            }
            configured=true;
            ReloadChart();
        }

        /// <summary>Replace the chart at a round boundary. Optional clock binds future MusicManager.</summary>
        public void LoadChart(NoteChart definition, INoteClock musicClock = null)
        {
            definition.Validate();
            var snapshot=JsonUtility.FromJson<NoteChart>(JsonUtility.ToJson(definition));
            AudioClip song=null;
            if(musicClock==null && !string.IsNullOrEmpty(snapshot.musicResource))
            {
                song=Resources.Load<AudioClip>(snapshot.musicResource);
                if(!song) throw new ArgumentException("找不到谱面对应的本地音乐："+snapshot.musicResource);
                foreach(var note in snapshot.notes)
                    if(note.hitTime+snapshot.rules.castWindowSeconds+snapshot.style.feedbackSeconds>=song.length)
                        throw new ArgumentException("Note 判定与反馈必须在音乐结束前完成。");
            }
            clock?.SetPaused(true);
            if(musicSource) musicSource.Stop();
            chart=snapshot;
            if(song)
            {
                if(!musicSource) musicSource=gameObject.AddComponent<AudioSource>();
                musicSource.clip=song;musicSource.volume=.55f;musicSource.playOnAwake=false;
                clock=new MusicNoteClock(musicSource);
            }
            else clock=musicClock??new PracticeNoteClock();
            clock.Reset();
            for(int p=0;p<2;p++)
            {
                timelines[p].LoadChart(chart,"P"+(p+1));
                foreach(var view in views[p].Values) Destroy(view.gameObject);
                views[p].Clear();hits[p]=combos[p]=0;lastResults[p]="等待开始";
                recoveryRequired[p]=false; recalibrated[p]=false;
            }
            DrainCast();loadError="";state=Session.Ready;
        }

        /// <summary>Times are seconds from the start of the round; position is per-player 0..1.</summary>
        public void ScheduleNote(string id, float appearTime, Vector2 position,
            float approachSeconds = 1.2f, float radius = .052f, NoteKind kind = NoteKind.Normal)
        {
            ScheduleNote(new NoteDefinition {id=id,appearTime=appearTime,hitTime=appearTime+approachSeconds,
                x=position.x,y=position.y,radius=radius,kind=kind});
        }

        /// <summary>Use when a chart already defines both appearTime and hitTime.</summary>
        public void ScheduleNote(NoteDefinition definition)
        {
            if(chart==null) throw new InvalidOperationException("先调用 LoadChart。");
            NoteChart.ValidateNote(definition);
            if(clock is MusicNoteClock music && definition.hitTime+chart.rules.castWindowSeconds+chart.style.feedbackSeconds>=music.Duration)
                throw new ArgumentException("新增 Note 必须在本首音乐结束前完成判定与反馈。");
            if(state==Session.Finished || definition.appearTime < SongTime)
                throw new ArgumentException("只能添加本轮尚未出现的 Note。");
            foreach(var e in timelines[0].Entries)
                if(e.Note.id==definition.id) throw new ArgumentException("重复 Note id："+definition.id);
            timelines[0].QueueNote(definition);timelines[1].QueueNote(definition);
            finishAt=0;
            // Keep the definition in the round snapshot, so restart retains scheduled notes.
            var list=new List<NoteDefinition>(chart.notes) {definition.Copy()};chart.notes=list.ToArray();
        }

        public void SetPaused(bool paused)
        {
            if(paused && state==Session.Playing) {clock.SetPaused(true);state=Session.Paused;BreakHistory();}
            else if(!paused && state==Session.Paused && AllInputsAvailable()) StartCountdown();
        }

        public void ReloadChart()
        {
            try
            {
                var text=File.ReadAllText(ChartPath);
                var replacement=JsonUtility.FromJson<NoteChart>(text);
                if(replacement==null) throw new ArgumentException("JSON 内容为空。");
                replacement.Validate();LoadChart(replacement);
                Debug.Log("NOTE CHART LOADED: "+ChartPath+" ("+replacement.notes.Length+" notes), music="+replacement.musicResource);
            }
            catch(Exception e)
            {
                // Keep the valid chart intact but pause; never silently run different notes.
                if(state==Session.Playing) SetPaused(true);
                loadError="谱面未加载："+e.Message;
                Debug.LogWarning(loadError);
            }
        }

        private void LateUpdate()
        {
            if(!configured) return;
            HandleKeys();
            for(int p=0;p<2;p++) frameInputs[p]=ReadInput(p);
            if(chart==null) return;
            // Remove the mode toggle: connected P2 joins at the next round boundary only.
            // An in-progress round keeps its players, so a disconnect still pauses everyone.
            if(state==Session.Ready || state==Session.Finished)
                playerCount=!mousePreview && inputs[1]?.IsConnected==true?2:1;
            bool recoveryActive=state==Session.Reconnecting || (state==Session.Countdown && HasRecovery());
            if(recoveryActive && Time.realtimeSinceStartupAsDouble >= recoveryDeadline)
            {Finish("连接中断 · 本轮结束");}
            else if(state==Session.Playing || state==Session.Countdown || state==Session.Paused)
            {
                if(!AllInputsAvailable()) BeginRecovery();
            }
            if(state==Session.Reconnecting)
                for(int p=0;p<playerCount;p++)
                {
                    if(!frameInputs[p].Available)
                    {
                        if(!recoveryRequired[p]) recoveryStamp[p]=CalibrationStamp(p);
                        recoveryRequired[p]=true;recalibrated[p]=false;
                        awaitingRecoverySample[p]=true;
                    }
                    else if(recoveryRequired[p])
                    {
                        // A new browser session/automatic baseline is not explicit recalibration.
                        if(awaitingRecoverySample[p]) {recoveryStamp[p]=CalibrationStamp(p);awaitingRecoverySample[p]=false;}
                        else if(CalibrationStamp(p)!=recoveryStamp[p]) recalibrated[p]=true;
                    }
                }
            if(state==Session.Countdown && Time.realtimeSinceStartupAsDouble >= countdownEnd)
            {
                state=Session.Playing;clock.SetPaused(false);BreakHistory();DrainCast();
                for(int p=0;p<2;p++)
                {recoveryRequired[p]=false;frameInputs[p]=new NoteInput(frameInputs[p].Position,frameInputs[p].Available,false);}
            }
            if(state==Session.Playing)
            {
                double now=clock.SongTime;
                for(int p=0;p<playerCount;p++)
                    timelines[p].Advance(now,frameInputs[p],new Vector2(cameras[p].pixelWidth,cameras[p].pixelHeight));
                bool complete=timelines[0].Completed && (playerCount==1 || timelines[1].Completed);
                if(complete)
                {
                    if(finishAt==0) finishAt=clock is MusicNoteClock music ? music.Duration : now+chart.style.feedbackSeconds;
                    if(now>=finishAt) Finish("练习完成");
                }
            }
            RenderNotes();
        }

        private void HandleKeys()
        {
            var k=Keyboard.current;if(k==null) return;
            if(k.f3Key.wasPressedThisFrame) ShowDiagnostics=!ShowDiagnostics;
            if(k.f2Key.wasPressedThisFrame) ToggleMouse();
            if(k.rKey.wasPressedThisFrame) ReloadChart();
            if(k.cKey.wasPressedThisFrame) MarkCalibrated(0);
            if(k.vKey.wasPressedThisFrame) MarkCalibrated(1);
            if(k.enterKey.wasPressedThisFrame) PrimaryAction();
            if(k.spaceKey.wasPressedThisFrame) { if(state==Session.Playing) SetPaused(true); else PrimaryAction(); }
        }
        private NoteInput ReadInput(int p)
        {
            if(mousePreview)
            {
                Vector2 pos=Mouse.current?.position.ReadValue()??new Vector2(-100,-100);
                Vector2 point=new Vector2((pos.x-cameras[p].pixelRect.x)/cameras[p].pixelWidth,pos.y/cameras[p].pixelHeight);
                return new NoteInput(point,true,Mouse.current?.leftButton.wasPressedThisFrame==true);
            }
            bool available=inputs[p]!=null && inputs[p].IsConnected;
            var projected=available?cameras[p].WorldToViewportPoint(inputs[p].WandTipWorldPosition):new Vector3(-10,-10,-1);
            var tip=projected.z>0?new Vector2(projected.x,projected.y):new Vector2(-10,-10);
            long latest=inputs[p]?.LatestCastSequence??-1;
            bool pressed=available && latest>=0 && latest!=castSequence[p];castSequence[p]=latest;
            return new NoteInput(tip,available,pressed);
        }
        private void BeginRound()
        {
            if(chart==null || !AllInputsAvailable()) return;
            clock.Reset();finishAt=0;
            for(int p=0;p<2;p++) {timelines[p].LoadChart(chart,"P"+(p+1));hits[p]=combos[p]=0;lastResults[p]="准备施法";recoveryRequired[p]=false;}
            DrainCast();StartCountdown();
        }
        private void StartCountdown() {clock.SetPaused(true);countdownEnd=Time.realtimeSinceStartupAsDouble+3;state=Session.Countdown;DrainCast();}
        private bool AllInputsAvailable()
        {
            for(int p=0;p<playerCount;p++) if(!mousePreview && inputs[p]?.IsConnected!=true) return false;
            return true;
        }
        private bool HasRecovery() => recoveryRequired[0]||recoveryRequired[1];
        private bool ReadyToResume()
        {
            if(!AllInputsAvailable()) return false;
            for(int p=0;p<playerCount;p++) if(recoveryRequired[p]&&!recalibrated[p]) return false;
            return true;
        }
        private void BeginRecovery()
        {
            clock.SetPaused(true);BreakHistory();
            if(!HasRecovery()) recoveryDeadline=Time.realtimeSinceStartupAsDouble+60;
            for(int p=0;p<playerCount;p++) if(!frameInputs[p].Available)
            {recoveryRequired[p]=true;recalibrated[p]=false;awaitingRecoverySample[p]=true;recoveryStamp[p]=CalibrationStamp(p);}
            state=Session.Reconnecting;
        }
        private string CalibrationStamp(int p)
        {
            return inputs[p]!=null && inputs[p].TryGetLatestPacket(out var packet)
                ? packet.streamId+":"+packet.calibrationId : "";
        }
        private void MarkCalibrated(int p) { if(inputs[p]?.IsConnected==true) recalibrated[p]=true; }
        private void Calibrate(int p)
        {if(inputs[p] is BrowserWandController wand) {wand.Recenter();MarkCalibrated(p);}}
        private void DrainCast() {for(int p=0;p<2;p++) castSequence[p]=inputs[p]?.LatestCastSequence??-1;}
        private void BreakHistory() {foreach(var timeline in timelines) timeline.BreakInputHistory();DrainCast();}
        private void Finish(string message)
        {clock.SetPaused(true);state=Session.Finished;for(int p=0;p<playerCount;p++) lastResults[p]=message;}
        private void ToggleMouse()
        {mousePreview=!mousePreview;if(chart!=null)LoadChart(chart);}
        private void PrimaryAction()
        {
            if(state==Session.Ready||state==Session.Finished) BeginRound();
            else if(state==Session.Playing) SetPaused(true);
            else if(state==Session.Paused) SetPaused(false);
            else if(state==Session.Reconnecting&&ReadyToResume()) StartCountdown();
        }
        private void OnJudged(int p,NoteJudgement result)
        {
            if(result.Grade==NoteGrade.Miss) combos[p]=0;
            else {hits[p]++;combos[p]++;}
            lastResults[p]=result.Grade.ToString();
            NoteJudged?.Invoke(result);
        }
        private MagicNoteGraphic CreateGraphic(int p,string label)
        {
            var go=new GameObject(label,typeof(RectTransform),typeof(CanvasRenderer),typeof(MagicNoteGraphic));
            go.transform.SetParent(panels[p],false);var rect=go.GetComponent<RectTransform>();
            rect.sizeDelta=new Vector2(600,600);
            return go.GetComponent<MagicNoteGraphic>();
        }
        private void RenderNotes()
        {
            for(int p=0;p<2;p++)
            {
                Vector2 size=panels[p].rect.size;
                foreach(var entry in timelines[p].Entries)
                {
                    var note=entry.Note;
                    bool visible=SongTime>=note.appearTime && SongTime<=note.hitTime+chart.rules.castWindowSeconds+chart.style.feedbackSeconds;
                    if(entry.Grade!=NoteGrade.Pending) visible=SongTime-entry.JudgedAt<=chart.style.feedbackSeconds;
                    // Show just the first target as a static preview before a round.
                    if(state==Session.Ready) visible=entry==timelines[p].Entries[0];
                    if(!visible) {if(views[p].TryGetValue(note.id,out var hidden))hidden.gameObject.SetActive(false);continue;}
                    if(!views[p].TryGetValue(note.id,out var view)) {view=CreateGraphic(p,"Note "+note.id);views[p].Add(note.id,view);}
                    view.gameObject.SetActive(true);
                    var rect=view.rectTransform;rect.anchorMin=rect.anchorMax=note.Position;rect.anchoredPosition=Vector2.zero;
                    rect.sizeDelta=Vector2.one*(note.radius*Mathf.Min(size.x,size.y)*Mathf.Max(3,chart.style.approachScale)*2+30);
                    view.Present(note.radius*Mathf.Min(size.x,size.y),NoteTimeline.ApproachProgress(note,SongTime),chart.style,note.kind,
                        entry.Grade,(float)((SongTime-entry.JudgedAt)/chart.style.feedbackSeconds),p<playerCount?1:.22f);
                }
                var point=frameInputs[p].Position;
                bool cursorVisible=frameInputs[p].Available && point.x>=0&&point.x<=1&&point.y>=0&&point.y<=1;
                cursors[p].gameObject.SetActive(cursorVisible);
                cursors[p].rectTransform.anchorMin=cursors[p].rectTransform.anchorMax=point;
                cursors[p].rectTransform.anchoredPosition=Vector2.zero;cursors[p].transform.SetAsLastSibling();
                cursors[p].Present(8,1,cursorStyle,NoteKind.Normal);
            }
        }

        private GUIStyle TextStyle(int size,Color color,bool center=false,bool latin=false)
        {return new GUIStyle(GUI.skin.label) {font=latin?latinFont:chineseFont,fontSize=size,alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft,normal={textColor=color}};}
        private void OnGUI()
        {
            if(!configured||ShowDiagnostics) return;
            var old=GUI.matrix;var oldColor=GUI.color;var oldEnabled=GUI.enabled;
            GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(Screen.width/1600f,Screen.height/900f,1));
            var gold=new Color(.94f,.79f,.48f);var soft=new Color(.67f,.68f,.78f);
            Fill(new Rect(0,0,1600,112),new Color(.025f,.018f,.055f,.95f));
            Fill(new Rect(0,762,1600,138),new Color(.025f,.018f,.055f,.96f));
            Fill(new Rect(799,0,2,762),new Color(.71f,.56f,.32f,.35f));
            Fill(new Rect(28,110,1544,1),new Color(.71f,.56f,.32f,.4f));
            for(int p=0;p<2;p++)
            {
                float x=30+p*800;
                GUI.Label(new Rect(x,15,580,38),"星辉试炼  /  P"+(p+1),TextStyle(32,gold));
                GUI.Label(new Rect(x,58,430,32),p<playerCount?$"命中 {hits[p]}   ·   连击 {combos[p]}":"连接 P2 后共同开始",TextStyle(24,soft));
                GUI.Label(new Rect(x+480,17,270,34),p<playerCount?lastResults[p]:"P2",TextStyle(24,gold,false,true));
                GUI.Label(new Rect(x+480,58,280,32),mousePreview?"鼠标测试中":inputs[p]?.IsConnected==true?"手机已连接":"等待手机连接",TextStyle(22,soft));
                if(chart!=null) DrawNoteLabels(p);
            }
            string hint=StateHint();
            GUI.Label(new Rect(25,770,1550,36),hint,TextStyle(22,gold,true));
            var button=new GUIStyle(GUI.skin.button) {font=chineseFont,fontSize=23};
            GUI.enabled=chart!=null && state!=Session.Countdown && (state==Session.Playing ||
                (state==Session.Reconnecting?ReadyToResume():AllInputsAvailable()));
            string action=state==Session.Playing?"暂停":state==Session.Paused||state==Session.Reconnecting?"确认继续":"开始练习";
            if(GUI.Button(new Rect(28,817,185,42),action,button)) PrimaryAction();
            GUI.enabled=true;
            if(GUI.Button(new Rect(228,817,210,42),"重新载入谱面",button)) ReloadChart();
            if(GUI.Button(new Rect(453,817,145,42),"校准 P1",button)) Calibrate(0);
            if(GUI.Button(new Rect(613,817,145,42),"校准 P2",button)) Calibrate(1);
            if(GUI.Button(new Rect(773,817,205,42),mousePreview?"切回手机控制":"鼠标测试（F2）",button)) ToggleMouse();
            if(GUI.Button(new Rect(993,817,245,42),"打开扫码页面",button)) Application.OpenURL("http://127.0.0.1:8766/pair");
            if(GUI.Button(new Rect(1253,817,315,42),"结束本轮",button)&&chart!=null) Finish("已结束本轮");
            GUI.Label(new Rect(30,864,1540,32),"将杖尖移入金色圈并保持，等外圈合拢  ·  Enter 开始 / Space 暂停 / R 载入谱面 / F3 连接详情",TextStyle(20,soft,true));
            GUI.enabled=oldEnabled;GUI.color=oldColor;GUI.matrix=old;
        }
        private void DrawNoteLabels(int p)
        {
            int index=0;
            foreach(var entry in timelines[p].Entries)
            {
                index++;var n=entry.Note;
                if(!views[p].TryGetValue(n.id,out var view)||!view.gameObject.activeSelf)continue;
                float x=p*800+n.x*800,y=(1-n.y)*900;
                if(entry.Grade==NoteGrade.Pending)
                    GUI.Label(new Rect(x-45,y-23,90,46),n.kind==NoteKind.Cast?"CAST":index.ToString("00"),TextStyle(26,new Color(1,.88f,.62f,p<playerCount?1:.25f),true,true));
                else if(SongTime-entry.JudgedAt<chart.style.feedbackSeconds)
                    GUI.Label(new Rect(x-100,y-25,200,50),entry.Grade.ToString(),TextStyle(26,entry.Grade==NoteGrade.Miss?chart.style.missColor:chart.style.hitColor,true,true));
            }
        }
        private string StateHint()
        {
            if(!string.IsNullOrEmpty(loadError)) return loadError;
            if(state==Session.Ready) return chart.title+"  ·  "+(mousePreview?"鼠标测试：移动光标到目标圈，点击开始练习":"连接手机并校准后，点击开始练习");
            if(state==Session.Countdown) return "准备  "+Math.Max(1,Math.Ceiling(countdownEnd-Time.realtimeSinceStartupAsDouble));
            if(state==Session.Reconnecting) return $"动作连接中断 · 本轮已暂停（{Math.Max(0,Math.Ceiling(recoveryDeadline-Time.realtimeSinceStartupAsDouble))} 秒）  重新连接、校准后确认继续";
            if(state==Session.Paused) return "已暂停 · 音乐、光圈和判定已同步暂停";
            if(state==Session.Finished) return lastResults[0]+" · 可以重新开始";
            return (mousePreview?"鼠标测试 · ":"")+chart.title+"   "+FormatTime(SongTime)+
                (clock is MusicNoteClock music?" / "+FormatTime(music.Duration):"");
        }
        private static string FormatTime(double value) => ((int)value/60).ToString("00")+":"+((int)value%60).ToString("00");
        private static void Fill(Rect rect,Color color)
        {var old=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;}
        private void OnDestroy()
        {clock?.SetPaused(true);if(chineseFont)Destroy(chineseFont);if(latinFont)Destroy(latinFont);}
    }
}
