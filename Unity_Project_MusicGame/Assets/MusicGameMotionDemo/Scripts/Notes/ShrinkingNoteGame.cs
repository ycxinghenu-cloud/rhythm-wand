using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Practice host only. Input mapping stays in BrowserWandController.</summary>
    public sealed partial class ShrinkingNoteGame : MonoBehaviour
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
        private PlayerScoringSession[] scores = { new PlayerScoringSession(), new PlayerScoringSession() };
        private string roundId;
        private readonly string[] lastResults = {"等待开始","等待开始"};
        private readonly MotionPacket[] recoveryBaseline = new MotionPacket[2];
        private readonly string[] inputStamp = new string[2];
        private readonly bool[] recoveryRequired = new bool[2], recalibrated = new bool[2];
        private readonly NoteStyle cursorStyle = new NoteStyle {
            targetColor = new Color(.65f,1,1), approachColor = new Color(.65f,1,1),
            showRunes = false, lineWidth = 1, approachScale = 1.1f };
        private Session state;
        // AI辅助：区分首次开局和中途续局，首轮倒计时隐藏音符，恢复倒计时保留场上已有的光圈。
        private bool playbackStarted;
        private INoteClock clock;
        private NoteChart chart;
        private Font chineseFont, latinFont;
        private GUIStyle gradeLabelStyle;
        private static readonly GUIContent PerfectCaption = new GUIContent(nameof(NoteGrade.Perfect));
        private bool configured, mousePreview;
        private int playerCount = 1;
        private double recoveryDeadline, countdownEnd, finishAt;
        private string loadError = "";
        private Canvas canvas;
        private AudioSource musicSource;

        private const string ApproachPreference = "RhythmWand.NotePractice.ApproachSeconds";
        private const string SizePreference = "RhythmWand.NotePractice.SizeScale";
        private const string TimingPreference = "RhythmWand.NotePractice.Timing.";
        private float approachSeconds = NoteRules.DefaultApproachSeconds;
        private float noteSizeScale = 1f, draftSizeScale = 1f;
        private Vector3 draftWindows;
        private Vector2 draftEarlyWindows;
        private bool draftAllEarlyPerfect, draftUseChartDefaults, timingSettingsOpen;
        private const string NormalTimingKey = TimingPreference + "NormalProfileV1";
        private NoteRules authoredRules = new NoteRules();
        private NormalTimingProfile normalTiming;

        [Serializable]
        private sealed class NormalTimingProfile
        {
            public bool useChartDefaults, allEarlyPerfect;
            public Vector2 early;
            public Vector3 late;
        }

        public event Action<NoteJudgement> NoteJudged;
        public event Action<NoteJudgement> NoteHitSoundRequested;
        public event Action<SpellResolution> SpellResolved;
        public event Action<NoteJudgement, RhythmWand.GameplayVFX.SpellVfxId> SpellCast;
        public bool ShowDiagnostics { get; private set; }
        public string ChartPath
        {
            get
            {
                string song = PveEnvironment.PveBattleSession.Instance?.SongId;
#if UNITY_EDITOR
                if (string.IsNullOrEmpty(song))
                    song = PlayerPrefs.GetString(NoteSongCatalog.EditorSongKey, NoteSongCatalog.Hedwig);
#endif
                return Path.Combine(Application.streamingAssetsPath, "Notes", NoteSongCatalog.ChartFile(song));
            }
        }
        public double SongTime => clock?.SongTime ?? 0;
        public float ApproachSeconds => approachSeconds;
        public float NoteSizeScale => noteSizeScale;
        private Vector3 ChartDefaultLateWindows => new Vector3(authoredRules.normalPerfectSeconds,
            authoredRules.normalGreatSeconds, authoredRules.normalWindowSeconds);
        private Vector2 ChartDefaultEarlyWindows => authoredRules.normalUseEarlyWindows
            ? new Vector2(authoredRules.normalEarlyPerfectSeconds, authoredRules.normalEarlyGreatSeconds)
            : new Vector2(authoredRules.normalPerfectSeconds, authoredRules.normalGreatSeconds);
        private bool ChartDefaultAllEarlyPerfect => authoredRules.normalAllEarlyPerfect;
        public Vector3 JudgementWindows => normalTiming?.late ?? ChartDefaultLateWindows;
        public Vector2 EarlyJudgementWindows => normalTiming?.early ?? ChartDefaultEarlyWindows;
        public bool AllEarlyPerfect => normalTiming?.allEarlyPerfect ?? ChartDefaultAllEarlyPerfect;
        public decimal GetScore(int playerIndex) => scores[playerIndex].TotalScore;
        public PlayerScoreSnapshot GetScoreSnapshot(int playerIndex) => scores[playerIndex].Snapshot;

        public void Configure(IMotionGestureSource p1, Camera c1, IMotionGestureSource p2, Camera c2, bool fixedPlaytestRules = false)
        {
            inputs[0]=p1; inputs[1]=p2; cameras[0]=c1; cameras[1]=c2;
            if (fixedPlaytestRules)
            {
                approachSeconds = .6f;
                noteSizeScale = 1.1f;
                normalTiming = new NormalTimingProfile {
                    early = new Vector2(.2f, 3f), late = new Vector3(.2f, .4f, .6f)
                };
            }
            else
            {
                float saved=PlayerPrefs.GetFloat(ApproachPreference,NoteRules.DefaultApproachSeconds);
                approachSeconds=NoteChart.Finite(saved)?Mathf.Clamp(saved,.4f,2f):NoteRules.DefaultApproachSeconds;
                LoadJudgementPreferences();
            }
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
            LoadHitSounds();
            for(int p=0;p<2;p++)
            {
                var panel=new GameObject("P"+(p+1)+" Note Viewport",typeof(RectTransform),typeof(RectMask2D));
                panel.transform.SetParent(go.transform,false);panels[p]=panel.GetComponent<RectTransform>();
                panels[p].anchorMin=new Vector2(p*.5f,0);panels[p].anchorMax=new Vector2((p+1)*.5f,1);
                panels[p].offsetMin=panels[p].offsetMax=Vector2.zero;
                cursors[p]=CreateGraphic(p,"Wand Tip Cursor");
                int player=p; timelines[p].Judged+=r=>OnJudged(player,r);
                // AI辅助：协助按实际施法事件选择音效：不施法的命中播闭镲，施法命中播魔咒声，漏击静音。
                timelines[p].HitWithoutSpell += _ => hitSoundSource.PlayOneShot(hatSound, HatGain);
                timelines[p].SpellCast += (result, spell) =>
                {
                    hitSoundSource.PlayOneShot(spellSound);
                    SpellCast?.Invoke(result, spell);
                };
            }
            configured=true;
            ReloadChart();
        }

        /// <summary>Replace the chart at a round boundary. Optional clock binds future MusicManager.</summary>
        public void LoadChart(NoteChart definition, INoteClock musicClock = null)
        {
            definition.Validate();
            var snapshot=JsonUtility.FromJson<NoteChart>(JsonUtility.ToJson(definition));
            var sourceRules = snapshot.rules.Copy();
            AudioClip song=null;
            if(musicClock==null && !string.IsNullOrEmpty(snapshot.musicResource))
            {
                song=Resources.Load<AudioClip>(snapshot.musicResource);
                if(!song) throw new ArgumentException("找不到谱面对应的本地音乐："+snapshot.musicResource);
                foreach(var note in snapshot.notes)
                    if(note.hitTime+snapshot.rules.WindowSeconds(note.kind)+snapshot.style.feedbackSeconds>=song.length)
                        throw new ArgumentException("Note 判定与反馈必须在音乐结束前完成。");
            }
            ApplyJudgementWindows(snapshot, sourceRules);
            BeginScoring(snapshot);
            clock?.SetPaused(true);
            if(musicSource) musicSource.Stop();
            chart=snapshot;
            authoredRules=sourceRules;
            if(song)
            {
                if (!musicSource)
                {
                    var music = new GameObject("Round Music");
                    music.transform.SetParent(transform, false);
                    musicSource = music.AddComponent<AudioSource>();
                    musicSource.playOnAwake = false;
                    music.AddComponent<RoundMusicGain>();
                }
                musicSource.clip = song;
                clock=new MusicNoteClock(musicSource);
            }
            else clock=musicClock??new PracticeNoteClock();
            UpdateRoundEnd();
            clock.Reset();
            playbackStarted=false;
            for(int p=0;p<2;p++)
            {
                timelines[p].LoadChart(chart,"P"+(p+1),approachSeconds,noteSizeScale);
                foreach(var view in views[p].Values) Destroy(view.gameObject);
                views[p].Clear();lastResults[p]="等待开始";
                recoveryRequired[p]=false; recalibrated[p]=false;
            }
            DrainCast();loadError="";state=Session.Ready;
            RoundReset?.Invoke();
        }

        /// <summary>Times are seconds from the start of the round; position is per-player 0..1.</summary>
        public void ScheduleNote(string id, float appearTime, Vector2 position,
            float approachSeconds = 1.2f, float radius = .026f, NoteKind kind = NoteKind.Normal)
        {
            ScheduleNote(new NoteDefinition {id=id,appearTime=appearTime,hitTime=appearTime+approachSeconds,
                x=position.x,y=position.y,radius=radius,kind=kind});
        }

        /// <summary>Use when a chart already defines both appearTime and hitTime.</summary>
        public void ScheduleNote(NoteDefinition definition)
        {
            if(chart==null) throw new InvalidOperationException("先调用 LoadChart。");
            NoteChart.ValidateNote(definition);
            if(clock is MusicNoteClock music && definition.hitTime+authoredRules.WindowSeconds(definition.kind)+chart.style.feedbackSeconds>=music.Duration)
                throw new ArgumentException("新增 Note 必须在本首音乐结束前完成判定与反馈。");
            if(state==Session.Finished || definition.appearTime < SongTime)
                throw new ArgumentException("只能添加本轮尚未出现的 Note。");
            foreach(var e in timelines[0].Entries)
                if(e.Note.id==definition.id) throw new ArgumentException("重复 Note id："+definition.id);
            var replacement=JsonUtility.FromJson<NoteChart>(JsonUtility.ToJson(chart));
            var list=new List<NoteDefinition>(replacement.notes) {definition.Copy()};
            replacement.notes=list.ToArray();
            var nextScores=Array.ConvertAll(scores, score=>score.WithChart(replacement));
            timelines[0].QueueNote(definition);timelines[1].QueueNote(definition);
            chart=replacement;
            UpdateRoundEnd();
            BindScores(nextScores);
            finishAt=0;
        }

        public void SetPaused(bool paused)
        {
            if(paused && state==Session.Playing) {clock.SetPaused(true);state=Session.Paused;BreakHistory();}
            else if(!paused && state==Session.Paused && AllInputsAvailable()) StartCountdown();
        }

        /// <summary>Practice-only global shrink duration; authored chart and music beats stay unchanged.</summary>
        public void SetApproachSeconds(float seconds)
        {
            if(!NoteChart.Finite(seconds) || seconds<.4f || seconds>2f)
                throw new ArgumentException("试玩缩圈时长应在 0.4～2.0 秒之间。");
            approachSeconds=seconds;
            if(chart!=null)
            {
                double now=SongTime;
                foreach(var timeline in timelines) timeline.SetApproachSeconds(seconds,now);
            }
            PlayerPrefs.SetFloat(ApproachPreference,seconds);
        }

        /// <summary>Set the next round's circle size relative to the authored layout. 1 means 100%.</summary>
        public void SetNoteSizeScale(float scale)
        {
            if(!NoteLayout.IsValidSizeScale(scale))
                throw new ArgumentOutOfRangeException(nameof(scale),"光圈大小必须在 50%～150% 之间。");
            noteSizeScale=scale;
            PlayerPrefs.SetFloat(SizePreference,scale);
        }

        /// <summary>Stage shared timing windows for the next round.</summary>
        public void SetJudgementWindows(float perfect,float great,float good)
        {
            if(!NoteChart.Finite(perfect)||!NoteChart.Finite(great)||!NoteChart.Finite(good)||
                perfect<.05f||perfect>1f||great-perfect<.0499f||great>1.5f||good-great<.0499f||good>2f)
                throw new ArgumentException("Perfect、Great、Good 上限应依次增大，至少相差 0.05 秒；最大分别为 1、1.5、2 秒。");
            if(chart!=null && clock is MusicNoteClock music)
                foreach(var note in chart.notes)
                    if(note.hitTime+good+chart.style.feedbackSeconds>=music.Duration)
                        throw new ArgumentException("此谱面结尾预留时间不足，不能把 Good 窗口调得这么长。");
            normalTiming=new NormalTimingProfile {early=new Vector2(perfect,great),late=new Vector3(perfect,great,good)};
        }

        private void LoadJudgementPreferences()
        {
            float size=PlayerPrefs.GetFloat(SizePreference,1f);
            noteSizeScale=NoteLayout.IsValidSizeScale(size)?size:1f;
            normalTiming=null;
            if (PlayerPrefs.HasKey(TimingPreference+"Perfect"))
            {
                try
                {
                    SetJudgementWindows(PlayerPrefs.GetFloat(TimingPreference+"Perfect",.3f),
                        PlayerPrefs.GetFloat(TimingPreference+"Great",.6f),PlayerPrefs.GetFloat(TimingPreference+"Good",1f));
                }
                catch (ArgumentException) { /* Keep chart defaults for invalid legacy values. */ }
            }
            if (!PlayerPrefs.HasKey(NormalTimingKey)) return;
            try
            {
                var saved=JsonUtility.FromJson<NormalTimingProfile>(PlayerPrefs.GetString(NormalTimingKey));
                if (saved==null) return;
                if (saved.useChartDefaults) normalTiming=null;
                else
                {
                    ValidateNormalWindows(saved.early,saved.late);
                    normalTiming=saved;
                }
            }
            catch (ArgumentException) { /* Keep the last valid fallback. */ }
        }

        private static void ValidateNormalWindows(Vector2 early, Vector3 late)
        {
            if (!NoteChart.Finite(early.x) || !NoteChart.Finite(early.y) || early.x<0 || early.x>2 ||
                early.y-early.x<.0499f || early.y>3 || !NoteChart.Finite(late.x) || !NoteChart.Finite(late.y) ||
                !NoteChart.Finite(late.z) || late.x<0 || late.x>2 || late.y-late.x<.0499f || late.y>3 ||
                late.z-late.y<.0499f || late.z>5)
                throw new ArgumentException("同一侧相邻档位的上限至少相差 0.05 秒。");
        }

        private void SaveTimingSettings(bool allEarlyPerfect,Vector2 early,Vector3 late,float size,bool useChartDefaults)
        {
            if (!NoteLayout.IsValidSizeScale(size)) throw new ArgumentOutOfRangeException(nameof(size));
            bool timingChanged=allEarlyPerfect!=AllEarlyPerfect || early!=EarlyJudgementWindows || late!=JudgementWindows;
            if (useChartDefaults || timingChanged)
            {
                if (!useChartDefaults) ValidateNormalWindows(early,late);
                var saved=new NormalTimingProfile {useChartDefaults=useChartDefaults,allEarlyPerfect=allEarlyPerfect,
                    early=early,late=late};
                PlayerPrefs.SetString(NormalTimingKey,JsonUtility.ToJson(saved));
                normalTiming=useChartDefaults?null:saved;
            }
            SetNoteSizeScale(size);
            PlayerPrefs.Save();
        }

        private void ApplyJudgementWindows(NoteChart target, NoteRules source)
        {
            var rules=source.Copy();
            if (normalTiming!=null)
            {
                rules.normalUseEarlyWindows=true;
                rules.normalAllEarlyPerfect=normalTiming.allEarlyPerfect;
                rules.normalEarlyPerfectSeconds=normalTiming.early.x;
                rules.normalEarlyGreatSeconds=normalTiming.early.y;
                rules.normalPerfectSeconds=normalTiming.late.x;
                rules.normalGreatSeconds=normalTiming.late.y;
                rules.normalWindowSeconds=normalTiming.late.z;
            }
            target.rules=rules;
        }

        private void UpdateRoundEnd()
        {
            if (!(clock is MusicNoteClock music)) return;
            double end=music.Duration;
            foreach(var note in chart.notes)
                end=Math.Max(end,note.hitTime+chart.rules.WindowSeconds(note.kind)+chart.style.feedbackSeconds);
            music.SetRoundEnd(end);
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
            UpdateAimCalibration();
            for(int p=0;p<2;p++) frameInputs[p]=ReadInput(p);
            if(chart==null) return;
            // Remove the mode toggle: connected P2 joins at the next round boundary only.
            // An in-progress round keeps its players, so a disconnect still pauses everyone.
            if(!integratedPresentation && (state==Session.Ready || state==Session.Finished))
                playerCount=!mousePreview && inputs[1]?.IsConnected==true?2:1;
            UpdateConnectionRecovery(Time.realtimeSinceStartupAsDouble);
            if(state==Session.Countdown && Time.realtimeSinceStartupAsDouble >= countdownEnd)
            {
                state=Session.Playing;clock.SetPaused(false);playbackStarted=true;BreakHistory();DrainCast();
                for(int p=0;p<2;p++)
                {recoveryRequired[p]=false;frameInputs[p]=new NoteInput(frameInputs[p].Position,frameInputs[p].Available,false);}
            }
            double now=SongTime;
            if(state==Session.Playing)
            {
                for(int p=0;p<playerCount;p++)
                    AdvancePlayer(p,now,new Vector2(cameras[p].pixelWidth,cameras[p].pixelHeight));
                bool complete=timelines[0].Completed && (playerCount==1 || timelines[1].Completed);
                if(complete)
                {
                    if(finishAt==0) finishAt=clock is MusicNoteClock music
                        ? Math.Min(music.RoundEnd,Math.Max(music.Duration,now+chart.style.feedbackSeconds))
                        : now+chart.style.feedbackSeconds;
                    if(now>=finishAt) Finish("练习完成",true);
                }
            }
            RenderNotes(now);
        }

        private void HandleKeys()
        {
            var k=Keyboard.current;if(k==null) return;
            if(aimSettingsOpen || pauseMenuOpen) return;
            if (timingSettingsOpen)
            {
                if (k.escapeKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
                    CloseTimingSettings();
                return;
            }
            if(k.f3Key.wasPressedThisFrame) ShowDiagnostics=!ShowDiagnostics;
            if(k.f2Key.wasPressedThisFrame) ToggleMouse();
            if(k.rKey.wasPressedThisFrame) ReloadChart();
            if(k.cKey.wasPressedThisFrame) {if(integratedPresentation) Calibrate(0);else MarkCalibrated(0);}
            if(k.vKey.wasPressedThisFrame) {if(integratedPresentation) Calibrate(1);else MarkCalibrated(1);}
            if(k.enterKey.wasPressedThisFrame) PrimaryAction();
            if(k.spaceKey.wasPressedThisFrame) { if(state==Session.Playing) SetPaused(true); else PrimaryAction(); }
        }
        private NoteInput ReadInput(int p)
        {
            if(mousePreview)
            {
                Vector2 pos=Mouse.current?.position.ReadValue()??new Vector2(-100,-100);
                Vector2 point=new Vector2((pos.x-cameras[p].pixelRect.x)/cameras[p].pixelWidth,(pos.y-cameras[p].pixelRect.y)/cameras[p].pixelHeight);
                return new NoteInput(point,true,Mouse.current?.leftButton.wasPressedThisFrame==true);
            }
            bool available=inputs[p]!=null && inputs[p].IsConnected;
            string stamp=CalibrationStamp(p);
            if(stamp!=inputStamp[p]) {timelines[p].BreakInputHistory();inputStamp[p]=stamp;}
            var projected=available?cameras[p].WorldToViewportPoint(inputs[p].WandTipWorldPosition):new Vector3(-10,-10,-1);
            // A tip behind the camera has no screen-space path to interpolate.
            var tip=projected.z>0?new Vector2(projected.x,projected.y):new Vector2(float.NaN,float.NaN);
            long latest=inputs[p]?.LatestCastSequence??-1;
            bool pressed=available && latest>=0 && latest!=castSequence[p];castSequence[p]=latest;
            return new NoteInput(tip,available,pressed);
        }
        private void AdvancePlayer(int p,double now,Vector2 viewport)
        {
            var input=frameInputs[p];
            timelines[p].Advance(now,input,viewport);
            if(mousePreview || !input.Available || !(inputs[p] is BrowserWandController wand)) return;
            while(wand.TryAdvanceCast())
            {
                castSequence[p]=wand.LatestCastSequence;
                timelines[p].Advance(now,new NoteInput(input.Position,true,true),viewport);
            }
        }
        private void BeginRound()
        {
            if(chart==null || !AllInputsAvailable()) return;
            ApplyJudgementWindows(chart,authoredRules);
            UpdateRoundEnd();
            BeginScoring(chart);
            clock.Reset();finishAt=0;
            playbackStarted=false;
            for(int p=0;p<2;p++) {timelines[p].LoadChart(chart,"P"+(p+1),approachSeconds,noteSizeScale);lastResults[p]="准备施法";recoveryRequired[p]=false;}
            DrainCast();StartCountdown();
            RoundReset?.Invoke();
        }
        private void BeginScoring(NoteChart definition)
        {
            var nextId=Guid.NewGuid().ToString("N");
            var next=new[]{new PlayerScoringSession(),new PlayerScoringSession()};
            for(int p=0;p<next.Length;p++) next[p].BeginGameplayRound(nextId,"P"+(p+1),definition);
            roundId=nextId;
            BindScores(next);
            ResetResultHistory();
        }
        private void BindScores(PlayerScoringSession[] next)
        {
            scores=next;
            foreach(var score in scores) score.SpellResolved+=ForwardResolution;
        }
        private void ForwardResolution(SpellResolution result) => SpellResolved?.Invoke(result);
        private void StartCountdown() {clock.SetPaused(true);countdownEnd=Time.realtimeSinceStartupAsDouble+3;state=Session.Countdown;DrainCast();}
        private bool AllInputsAvailable()
        {
            for(int p=0;p<playerCount;p++) if(!mousePreview && inputs[p]?.IsConnected!=true) return false;
            return true;
        }
        // AI辅助：协助排查重连后无法继续，分别检查通道恢复与玩家校准状态。
        private bool NeedsRecoveryCalibration()
        {
            for(int p=0;p<playerCount;p++) if(recoveryRequired[p]&&!recalibrated[p]) return true;
            return false;
        }
        private void UpdateConnectionRecovery(double now)
        {
            if(state==Session.Playing || state==Session.Paused || state==Session.Countdown)
            {
                for(int p=0;p<playerCount;p++)
                {
                    if(frameInputs[p].Available) continue;
                    clock.SetPaused(true);BreakHistory();
                    recoveryDeadline=now+60;
                    state=Session.Reconnecting;
                    string lastFrame="no accepted pose";
                    if(inputs[p]!=null && inputs[p].TryGetLatestPacket(out var last) && last!=null)
                        lastFrame=last.serverTimestamp>0 ? $"last seq={last.seq}, relay frame age={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-last.serverTimestamp} ms"
                            : $"last seq={last.seq}";
                    Debug.Log($"ROUND INPUT PAUSED: P{p+1}, {lastFrame}, song={SongTime:F3}s");
                    break;
                }
            }
            if(state!=Session.Reconnecting) return;
            if(now>=recoveryDeadline) {Finish("连接中断 · 本轮结束");return;}
            for(int p=0;p<playerCount;p++) ObserveRecoveryInput(p,frameInputs[p].Available);
        }
        private void ObserveRecoveryInput(int p,bool available)
        {
            MotionPacket packet=null;
            inputs[p]?.TryGetLatestPacket(out packet);
            if(!available)
            {
                recoveryBaseline[p]=packet;recoveryRequired[p]=true;recalibrated[p]=false;
                return;
            }
            if(!recoveryRequired[p] || packet==null) return;
            var previous=recoveryBaseline[p];
            // A reconnect can change streams and restart the phone calibration counter.
            if(previous==null || packet.streamId!=previous.streamId) recalibrated[p]=false;
            else if(packet.calibrationId>previous.calibrationId) recalibrated[p]=true;
            recoveryBaseline[p]=packet;
        }
        private string CalibrationStamp(int p)
        {
            return inputs[p]!=null && inputs[p].TryGetLatestPacket(out var packet)
                ? packet.streamId+":"+packet.calibrationId : "";
        }
        private void MarkCalibrated(int p) { timelines[p].BreakInputHistory();if(inputs[p]?.IsConnected==true) recalibrated[p]=true; }
        private void Calibrate(int p)
        {
            if(inputs[p]?.IsConnected!=true) return;
            if(inputs[p] is BrowserWandController wand) wand.Recenter();
            else if(inputs[p] is VirtualArmController arm) arm.Calibrate();
            else if(inputs[p] is CylinderMotionController cylinder) cylinder.Calibrate();
            else return;
            MarkCalibrated(p);
        }
        private string ContinueLabel => state==Session.Reconnecting && AllInputsAvailable() && NeedsRecoveryCalibration()
            ? "校准并继续" : "确认继续";
        private void DrainCast()
        {
            for(int p=0;p<2;p++)
            {
                if(inputs[p] is BrowserWandController wand) wand.DiscardPendingCasts();
                castSequence[p]=inputs[p]?.LatestCastSequence??-1;
            }
        }
        private void BreakHistory() {foreach(var timeline in timelines) timeline.BreakInputHistory();DrainCast();}
        private void Finish(string message,bool completed=false)
        {
            if(state==Session.Finished) return;
            clock?.SetPaused(true);state=Session.Finished;
            for(int p=0;p<playerCount;p++) {
                var result=scores[p].EndRound(completed).Snapshot;
                if(integratedPresentation) RecordResultHistory(p,result.TotalScore);
                lastResults[p]=message+" · "+(result.Completed?result.Rank:"未完成")+" · "+
                    PlayerScoringSession.FormatScore(result.TotalScore);
            }
            if (integratedPresentation) ResultsReady?.Invoke(BuildWebResultJson());
        }
        private void ToggleMouse()
        {mousePreview=!mousePreview;if(chart!=null)LoadChart(chart);}
        private void PrimaryAction()
        {
            if(state==Session.Ready||state==Session.Finished) BeginRound();
            else if(state==Session.Playing) SetPaused(true);
            else if(state==Session.Paused) SetPaused(false);
            else if(state==Session.Reconnecting && AllInputsAvailable() && Time.realtimeSinceStartupAsDouble<recoveryDeadline)
            {
                for(int p=0;p<playerCount;p++)
                {
                    ObserveRecoveryInput(p,true);
                    if(recoveryRequired[p]&&!recalibrated[p]) Calibrate(p);
                }
                if(NeedsRecoveryCalibration()) return;
                Array.Clear(recoveryRequired,0,recoveryRequired.Length);
                Debug.Log($"ROUND INPUT RESTORED: confirmed, song={SongTime:F3}s");
                StartCountdown();
            }
        }
        private void OnJudged(int p,NoteJudgement result)
        {
            var status=scores[p].Submit(roundId,result,Math.Max(SongTime,result.JudgedAt));
            if(status==SubmissionStatus.Rejected||status==SubmissionStatus.Duplicate) return;
            lastResults[p]=$"<color=#{ColorUtility.ToHtmlStringRGB(GradeColor(result.Grade))}>{result.Grade}</color>";
            if (result.Grade != NoteGrade.Miss)
            {
                bool isCast = result.Kind == NoteKind.Cast;
                NoteHitSoundRequested?.Invoke(result);
                if (isCast && !mousePreview && inputs[p] is BrowserWandController wand)
                    wand.ConfirmCastHit(castSequence[p]);
            }
            NoteJudged?.Invoke(result);
        }
        private MagicNoteGraphic CreateGraphic(int p,string label)
        {
            var go=new GameObject(label,typeof(RectTransform),typeof(CanvasRenderer),typeof(MagicNoteGraphic));
            go.transform.SetParent(panels[p],false);var rect=go.GetComponent<RectTransform>();
            rect.sizeDelta=new Vector2(600,600);
            return go.GetComponent<MagicNoteGraphic>();
        }
        private void RenderNotes(double now)
        {
            var session = PveEnvironment.PveBattleSession.Instance;
            string sceneId = integratedPresentation && session ? session.CurrentSceneId : null;
            for(int p=0;p<2;p++)
            {
                Vector2 size=panels[p].rect.size;
                NoteVisualTheme? palette = sceneId == null ? null : NoteVisualTheme.ForScene(sceneId, p);
                foreach(var entry in timelines[p].Entries)
                {
                    var note=entry.Note;
                    bool visible=playbackStarted && (entry.Grade==NoteGrade.Pending
                        ? now>=note.appearTime && now<=note.hitTime+chart.rules.WindowSeconds(note.kind)+chart.style.feedbackSeconds
                        : now-entry.JudgedAt<=chart.style.feedbackSeconds);
                    if(!visible) {if(views[p].TryGetValue(note.id,out var hidden))hidden.gameObject.SetActive(false);continue;}
                    if(!views[p].TryGetValue(note.id,out var view)) {view=CreateGraphic(p,"Note "+note.id);views[p].Add(note.id,view);}
                    view.gameObject.SetActive(true);
                    var rect=view.rectTransform;rect.anchorMin=rect.anchorMax=note.Position;rect.anchoredPosition=Vector2.zero;
                    float pixelRadius=note.radius*Mathf.Min(size.x,size.y);
                    rect.sizeDelta=Vector2.one*MagicNoteGraphic.GraphicDiameter(pixelRadius,chart.style.approachScale);
                    view.Present(pixelRadius,entry.ApproachTravel(now),chart.style,note.kind,
                        entry.Grade,(float)((now-entry.JudgedAt)/chart.style.feedbackSeconds),p<playerCount?1:.22f,
                        entry.ApproachOpacity(now),entry.LateProgress(now),palette);
                }
                RenderBossAttacks(p,now);
                var point=frameInputs[p].Position;
                bool cursorVisible=frameInputs[p].Available && point.x>=0&&point.x<=1&&point.y>=0&&point.y<=1;
                cursors[p].gameObject.SetActive(cursorVisible);
                if(cursorVisible) cursors[p].rectTransform.anchorMin=cursors[p].rectTransform.anchorMax=point;
                cursors[p].rectTransform.anchoredPosition=Vector2.zero;cursors[p].transform.SetAsLastSibling();
                cursors[p].PresentCursor(8,cursorStyle);
            }
        }

        private GUIStyle TextStyle(int size,Color color,bool center=false,bool latin=false,bool richText=false)
        {return new GUIStyle(GUI.skin.label) {font=latin?latinFont:chineseFont,fontSize=size,richText=richText,alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft,normal={textColor=color}};}
        private void OnGUI()
        {
            if(!configured||ShowDiagnostics) return;
            if(integratedPresentation) {DrawIntegratedGui();return;}
            var old=GUI.matrix;var oldColor=GUI.color;var oldEnabled=GUI.enabled;
            GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(Screen.width/1600f,Screen.height/900f,1));
            GUI.enabled=oldEnabled&&!timingSettingsOpen;
            var gold=new Color(.94f,.79f,.48f);var soft=new Color(.67f,.68f,.78f);
            Fill(new Rect(0,0,1600,112),new Color(.025f,.018f,.055f,.95f));
            Fill(new Rect(0,762,1600,138),new Color(.025f,.018f,.055f,.96f));
            Fill(new Rect(799,0,2,762),new Color(.71f,.56f,.32f,.35f));
            Fill(new Rect(28,110,1544,1),new Color(.71f,.56f,.32f,.4f));
            for(int p=0;p<2;p++)
            {
                float x=30+p*800;
                GUI.Label(new Rect(x,15,310,38),"星辉试炼  /  P"+(p+1),TextStyle(32,gold));
                GUI.Label(new Rect(x+310,17,235,36),"得分 "+PlayerScoringSession.FormatScore(GetScore(p)),TextStyle(28,gold));
                GUI.Label(new Rect(x,58,430,32),p<playerCount?$"命中 {scores[p].Hits}   ·   连击 {scores[p].Combo}":"连接 P2 后共同开始",TextStyle(24,soft));
                GUI.Label(new Rect(x+555,17,205,34),p<playerCount?lastResults[p]:"P2",TextStyle(24,gold,latin:true,richText:true));
                GUI.Label(new Rect(x+480,58,280,32),mousePreview?"鼠标测试中":inputs[p]?.IsConnected==true?"手机已连接":"等待手机连接",TextStyle(22,soft));
                if(chart!=null) DrawNoteLabels(p);
            }
            string hint=StateHint();
            GUI.Label(new Rect(210,770,1360,36),hint,TextStyle(22,gold,true));
            var button=new GUIStyle(GUI.skin.button) {font=chineseFont,fontSize=23};
            GUI.enabled=oldEnabled&&!timingSettingsOpen&&state!=Session.Countdown&&state!=Session.Reconnecting;
            if(GUI.Button(new Rect(28,772,172,34),"判定设置",button))
            {
                OpenTimingSettings();
            }
            GUI.enabled=oldEnabled&&!timingSettingsOpen&&chart!=null && state!=Session.Countdown && (state==Session.Playing ||
                AllInputsAvailable());
            string action=state==Session.Playing?"暂停":state==Session.Paused||state==Session.Reconnecting?ContinueLabel:"开始练习";
            if(GUI.Button(new Rect(28,817,185,42),action,button)) PrimaryAction();
            GUI.enabled=oldEnabled&&!timingSettingsOpen;
            if(GUI.Button(new Rect(228,817,210,42),"重新载入谱面",button)) ReloadChart();
            if(GUI.Button(new Rect(453,817,145,42),"校准 P1",button)) Calibrate(0);
            if(GUI.Button(new Rect(613,817,145,42),"校准 P2",button)) Calibrate(1);
            if(GUI.Button(new Rect(773,817,205,42),mousePreview?"切回手机控制":"鼠标测试（F2）",button)) ToggleMouse();
            if(GUI.Button(new Rect(993,817,245,42),"打开扫码页面",button)) Application.OpenURL("http://127.0.0.1:8766/pair");
            if(GUI.Button(new Rect(1253,817,315,42),"结束本轮",button)&&chart!=null) Finish("已结束本轮");
            GUI.Label(new Rect(30,864,240,32),$"缩圈时长：{approachSeconds:0.0} 秒",TextStyle(22,gold));
            float duration=approachSeconds;
            if(GUI.Button(new Rect(275,866,36,28),"−",button)) duration-=.1f;
            GUI.color=gold;
            duration=GUI.HorizontalSlider(new Rect(325,875,330,20),duration,.4f,2f);
            GUI.color=oldColor;
            if(GUI.Button(new Rect(670,866,36,28),"+",button)) duration+=.1f;
            duration=Mathf.Clamp(Mathf.Round(duration*10)/10,.4f,2f);
            if(Mathf.Abs(duration-approachSeconds)>.001f) SetApproachSeconds(duration);
            var active=chart?.rules;
            GUI.Label(new Rect(730,864,840,32),active==null?"越小缩圈越快":
                $"本轮迟到上限：Perfect {active.normalPerfectSeconds:0.00}s  Great {active.normalGreatSeconds:0.00}s  Good {active.normalWindowSeconds:0.00}s",TextStyle(20,soft));
            GUI.enabled=oldEnabled;
            if(timingSettingsOpen) DrawTimingSettings(gold,soft,button);
            GUI.enabled=oldEnabled;GUI.color=oldColor;GUI.matrix=old;
        }
        private string timingSettingsError="";
        private void OpenTimingSettings()
        {
            SetPaused(true);
            draftWindows = JudgementWindows;
            draftEarlyWindows = EarlyJudgementWindows;
            draftAllEarlyPerfect = AllEarlyPerfect;
            draftSizeScale = noteSizeScale;
            draftUseChartDefaults = false;
            timingSettingsError = "";
            timingSettingsOpen = true;
        }

        private void CloseTimingSettings()
        {
            try
            {
                SaveTimingSettings(draftAllEarlyPerfect, draftEarlyWindows, draftWindows,
                    draftSizeScale, draftUseChartDefaults);
                timingSettingsError = "";
                timingSettingsOpen = false;
            }
            catch (ArgumentException ex)
            {
                timingSettingsError = ex.Message;
            }
        }

        private void DrawTimingSettings(Color gold, Color soft, GUIStyle button)
        {
            Fill(new Rect(0, 0, 1600, 900), new Color(.015f, .01f, .03f, .87f));
            Fill(new Rect(210, 116, 1180, 670), new Color(.07f, .045f, .11f, 1));
            Fill(new Rect(210, 116, 1180, 2), gold);
            GUI.Label(new Rect(254, 140, 1092, 45), "音符判定与光圈大小", TextStyle(32, gold, true));
            GUI.Label(new Rect(254, 192, 1092, 38), "以外圈合拢为零点。普通圈按首次入圈时刻，粉色圈按圈内点击「释放」的时刻。", TextStyle(22, soft, true));

            Vector2 oldEarly = draftEarlyWindows;
            Vector3 oldLate = draftWindows;
            bool oldAllPerfect = draftAllEarlyPerfect;
            GUI.Label(new Rect(256, 256, 170, 42), "提前命中", TextStyle(27, gold));
            if (GUI.Button(new Rect(469, 256, 292, 42),
                draftAllEarlyPerfect ? "提前全部 Perfect：开" : "提前全部 Perfect：关", button))
                draftAllEarlyPerfect = !draftAllEarlyPerfect;
            GUI.Label(new Rect(837, 256, 490, 42), "迟到命中", TextStyle(27, gold));
            Fill(new Rect(799, 255, 1, 253), new Color(soft.r, soft.g, soft.b, .38f));

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && !draftAllEarlyPerfect;
            draftEarlyWindows.x = TimingSlider(256, 328, "Perfect 上限", draftEarlyWindows.x, 0, 2f, gold, button);
            draftEarlyWindows.y = TimingSlider(256, 399, "Great 上限", Mathf.Max(draftEarlyWindows.y, draftEarlyWindows.x + .05f),
                draftEarlyWindows.x + .05f, 3f, gold, button);
            GUI.enabled = previousEnabled;
            GUI.Label(new Rect(256, 469, 520, 38), draftAllEarlyPerfect
                ? "提前命中均记 Perfect。" : "提前超过 Great 上限时记 Good。", TextStyle(21, soft));

            draftWindows.x = TimingSlider(837, 328, "Perfect 上限", draftWindows.x, 0, 2f, gold, button);
            draftWindows.y = TimingSlider(837, 399, "Great 上限", Mathf.Max(draftWindows.y, draftWindows.x + .05f),
                draftWindows.x + .05f, 3f, gold, button);
            draftWindows.z = TimingSlider(837, 470, "Good 上限", Mathf.Max(draftWindows.z, draftWindows.y + .05f),
                draftWindows.y + .05f, 5f, gold, button);
            if (oldEarly != draftEarlyWindows || oldLate != draftWindows || oldAllPerfect != draftAllEarlyPerfect)
                draftUseChartDefaults = false;

            Fill(new Rect(256, 534, 1088, 1), new Color(soft.r, soft.g, soft.b, .38f));
            GUI.Label(new Rect(256, 554, 360, 42), $"光圈大小  {draftSizeScale:0%}", TextStyle(25, gold));
            draftSizeScale = StepSlider(new Rect(624, 557, 720, 36), draftSizeScale,
                NoteLayout.MinSizeScale, NoteLayout.MaxSizeScale, button);

            if (!string.IsNullOrEmpty(timingSettingsError))
                GUI.Label(new Rect(254, 613, 1092, 45), timingSettingsError, TextStyle(21, new Color(1f, .58f, .52f), true));
            else
                GUI.Label(new Rect(254, 613, 1092, 45), "迟到超过 Good 上限记 Miss。保存的改动从下一轮起生效。", TextStyle(21, soft, true));

            if (GUI.Button(new Rect(433, 686, 292, 52), "恢复默认", button))
            {
                draftEarlyWindows = ChartDefaultEarlyWindows;
                draftWindows = ChartDefaultLateWindows;
                draftAllEarlyPerfect = ChartDefaultAllEarlyPerfect;
                draftSizeScale = 1f;
                draftUseChartDefaults = true;
                timingSettingsError = "";
            }
            if (GUI.Button(new Rect(851, 686, 315, 52), "保存并关闭", button))
                CloseTimingSettings();
        }

        private float TimingSlider(float x, float y, string label, float value, float minimum,
            float maximum, Color gold, GUIStyle button)
        {
            GUI.Label(new Rect(x, y, 224, 42), $"{label}  {value:0.00} 秒", TextStyle(22, gold));
            return StepSlider(new Rect(x + 225, y + 3, 282, 36), value, minimum, maximum, button);
        }

        private static float StepSlider(Rect rect, float value, float minimum, float maximum, GUIStyle button)
        {
            float previous = value;
            const float buttonWidth = 39f, gap = 12f;
            if (GUI.Button(new Rect(rect.x, rect.y, buttonWidth, rect.height), "−", button)) value -= .05f;
            value = GUI.HorizontalSlider(new Rect(rect.x + buttonWidth + gap, rect.center.y - 3,
                rect.width - 2 * (buttonWidth + gap), 20), value, minimum, maximum);
            if (GUI.Button(new Rect(rect.xMax - buttonWidth, rect.y, buttonWidth, rect.height), "+", button)) value += .05f;
            return Mathf.Approximately(previous, value) ? previous : Mathf.Clamp(Mathf.Round(value * 20) / 20, minimum, maximum);
        }
        private void DrawNoteLabels(int p)
        {
            if (Event.current.type != EventType.Repaint) return;
            double now = SongTime;
            foreach(var entry in timelines[p].Entries)
            {
                if(entry.Grade==NoteGrade.Pending) continue;
                var n=entry.Note;
                if(!views[p].TryGetValue(n.id,out var view)||!view.gameObject.activeSelf)continue;
                var viewport=cameras[p].rect;
                float x=(viewport.x+n.x*viewport.width)*1600,y=(1-viewport.y-n.y*viewport.height)*900;
                float age=(float)(now-entry.JudgedAt);
                if(age>=0 && age<chart.style.feedbackSeconds)
                    DrawGradeLabel(new Rect(x-100,y-25,200,50),entry.Grade,age,chart.style.feedbackSeconds);
            }
        }

        // AI辅助：协助按小组选定的亮金、浅紫、绿色和红色区分四种命中结果。
        private static Color32 GradeColor(NoteGrade grade)
        {
            switch (grade)
            {
                case NoteGrade.Perfect: return new Color32(255, 210, 74, 255);
                case NoteGrade.Great:   return new Color32(216, 180, 255, 255);
                case NoteGrade.Good:    return new Color32(101, 239, 140, 255);
                case NoteGrade.Miss:    return new Color32(255, 86, 96, 255);
                default:                return new Color32(255, 255, 255, 255);
            }
        }

        private void DrawGradeLabel(Rect bounds, NoteGrade grade, float age, float duration)
        {
            if (gradeLabelStyle == null)
            {
                gradeLabelStyle = TextStyle(26, Color.white, center:true, latin:true);
                gradeLabelStyle.fontStyle = FontStyle.Bold;
            }
            string label = grade.ToString();
            Rect shadow = bounds;
            shadow.position += new Vector2(1.5f, 2f);
            gradeLabelStyle.normal.textColor = new Color32(30, 17, 39, 235);
            GUI.Label(shadow, label, gradeLabelStyle);
            gradeLabelStyle.normal.textColor = GradeColor(grade);
            GUI.Label(bounds, label, gradeLabelStyle);

            // A single glint crosses the gold letters, clipped to the glyphs.
            float shineDuration = Mathf.Min(.22f, duration);
            if (grade != NoteGrade.Perfect || age >= shineDuration) return;
            float width = gradeLabelStyle.CalcSize(PerfectCaption).x;
            float band = width * .18f;
            float left = bounds.center.x - width * .5f - band + (width + band) * (age / shineDuration);
            GUI.BeginClip(new Rect(left, bounds.y, band, bounds.height));
            gradeLabelStyle.normal.textColor = new Color32(255, 249, 206, 255);
            GUI.Label(new Rect(bounds.x - left, 0, bounds.width, bounds.height), PerfectCaption, gradeLabelStyle);
            GUI.EndClip();
        }
        private string StateHint()
        {
            if(!string.IsNullOrEmpty(loadError)) return loadError;
            // AI辅助：三首正式谱面已在JSON的title中去掉版本后缀，这里直接显示谱面曲名。
            if(state==Session.Ready) return chart.title+"  ·  "+(mousePreview?"鼠标测试：移动光标到目标圈，点击开始练习":"连接手机并校准后，点击开始练习");
            if(state==Session.Countdown) return "准备  "+Math.Max(1,Math.Ceiling(countdownEnd-Time.realtimeSinceStartupAsDouble));
            if(state==Session.Reconnecting)
            {
                var remaining=Math.Max(0,Math.Ceiling(recoveryDeadline-Time.realtimeSinceStartupAsDouble));
                if(!AllInputsAvailable()) {
                    string missing=inputs[0]?.IsConnected!=true?(playerCount==2 && inputs[1]?.IsConnected!=true?"P1、P2":"P1"):"P2";
                    return $"本轮已暂停（剩余 {remaining} 秒） · 等待 {missing} 的动作数据，请将手机控制页置于前台";
                }
                return NeedsRecoveryCalibration() ? $"动作已恢复（剩余 {remaining} 秒） · 请恢复自然握姿，点击「校准并继续」"
                    : $"动作已恢复并校准（剩余 {remaining} 秒） · 点击「确认继续」";
            }
            if(state==Session.Paused) return "已暂停 · 音乐、光圈和判定已同步暂停";
            if(state==Session.Finished) return lastResults[0]+" · 可以重新开始";
            return (mousePreview?"鼠标测试 · ":"")+chart.title+"   "+FormatTime(SongTime)+
                (clock is MusicNoteClock music?" / "+FormatTime(music.Duration):"");
        }
        private static string FormatTime(double value) => ((int)value/60).ToString("00")+":"+((int)value%60).ToString("00");
        private static void Fill(Rect rect,Color color)
        {var old=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;}
        private void OnDestroy()
        {clock?.SetPaused(true);if(chineseFont)Destroy(chineseFont);if(latinFont)Destroy(latinFont);if(pauseMenuFont)Destroy(pauseMenuFont);}
    }
}
