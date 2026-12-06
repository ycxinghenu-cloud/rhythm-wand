using System;
using System.Collections.Generic;
using System.IO;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class ShrinkingNoteChecks
    {
        private static int checks;
        private static void Require(bool value,string message)
        {checks++;if(!value)throw new Exception("NOTE CHECK FAILED: "+message);}
        private static void Reject(Action action,string message)
        {bool rejected=false;try{action();}catch(ArgumentException){rejected=true;}Require(rejected,message);}
        private static NoteDefinition Note(string id="a",float hit=4,NoteKind kind=NoteKind.Normal) =>
            new NoteDefinition {id=id,appearTime=.5f,hitTime=hit,x=.5f,y=.5f,radius=.1f,kind=kind};
        private static NoteChart Chart(params NoteDefinition[] notes)=>new NoteChart {notes=notes};
        private static NoteInput Input(float x=.5f,float y=.5f,bool cast=false,bool available=true)=>new NoteInput(new Vector2(x,y),available,cast);
        private static readonly Vector2 Size=new Vector2(800,900);

        // Move 16 pixels either side of the left boundary, so the crossing is at 'at'.
        // Two samples let the judge interpolate contact rather than depend on a rendered frame.
        private static void Arrive(NoteTimeline timeline,NoteDefinition note,double at)
        {
            float edge=note.x-note.radius;
            timeline.Advance(at-.05,Input(edge-.02f,note.y),Size);
            timeline.Advance(at+.05,Input(edge+.02f,note.y),Size);
        }

        [MenuItem("Tools/Rhythm Wand/Verify Shrinking Notes")]
        public static void Run() => Run(true);
        public static void Run(bool validateLegacySpacing)
        {
            checks=0;
            var file=Path.Combine(Application.streamingAssetsPath,"Notes/practice-notes.json");
            var chart=JsonUtility.FromJson<NoteChart>(File.ReadAllText(file));chart.Validate();
            Require(chart.notes.Length>0,"editable chart imported and validated");
            var n=Note();
            Require(Mathf.Abs(n.ApproachSeconds-3.5f)<.001f,"custom slow charts remain supported");
            Require(NoteTimeline.ApproachProgress(n,0)==0,"not visible before appearTime");
            Require(NoteTimeline.ApproachProgress(n,.5)==0,"appearance starts with full approach ring");
            Require(Mathf.Abs(NoteTimeline.ApproachProgress(n,2.25)-.5f)<.0001f,"time-based shrink midpoint");
            Require(NoteTimeline.ApproachProgress(n,4)==1,"rings coincide at target beat");
            var timeline=new NoteTimeline();var results=new List<NoteJudgement>();timeline.Judged+=results.Add;
            void Reset(params NoteDefinition[] notes) {results.Clear();timeline.LoadChart(Chart(notes),"P1");}
            foreach(double sign in new[]{-1d,1d})
                foreach(var sample in new[]{(0d,NoteGrade.Perfect),(.3,NoteGrade.Perfect),(.3001,NoteGrade.Great),
                    (.6,NoteGrade.Great),(.6001,NoteGrade.Good),(1d,NoteGrade.Good)})
                {
                    Reset(n);double at=n.hitTime+sign*sample.Item1;Arrive(timeline,n,at);
                    Require(results.Count==1 && results[0].Grade==sample.Item2,"symmetric arrival threshold "+(sign*sample.Item1));
                    Require(Math.Abs(results[0].JudgedAt-at)<.000001 && Math.Abs(results[0].TimingErrorSeconds-sign*sample.Item1)<.000001,
                        "event reports interpolated arrival and signed timing error");
                }
            timeline.Advance(6,Input(),Size);Require(results.Count==1,"one judgement per player/note");
            Reset(n);Arrive(timeline,n,2.9);Require(results.Count==0,"contact strictly before early window stays pending");
            timeline.Advance(3.02,Input(.41f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good&&Math.Abs(results[0].JudgedAt-3)<.000001,
                "already-held tip scores Good when window opens instead of requiring re-entry");
            timeline.Advance(4,Input(.41f),Size);timeline.Advance(5.001,Input(.41f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"early hold cannot upgrade to Perfect or become Miss");
            Reset(n);timeline.Advance(2.7,Input(.3f),Size);timeline.Advance(2.9,Input(.7f),Size);timeline.Advance(3.02,Input(.7f),Size);
            Require(results.Count==0,"sweep ending before the early window does not count as held contact");
            Reset(n);Arrive(timeline,n,5.0002);Require(results.Count==1&&results[0].Grade==NoteGrade.Miss,"outside late window misses");
            Reset(n);timeline.Advance(4,Input(.38f),Size);Require(results.Count==0,"missing exact beat still leaves late window");
            Arrive(timeline,n,4.80);Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"late arrival can hit before deadline");
            Reset(n);Arrive(timeline,n,3.2);timeline.Advance(4,Input(),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"early Good is final, holding to beat cannot upgrade it");
            Reset(n);timeline.Advance(2.7,Input(.3f),Size);timeline.Advance(2.9,Input(),Size);
            Require(results.Count==0,"entering too early leaves note pending");
            timeline.Advance(2.95,Input(.3f),Size);timeline.Advance(3.8,Input(.38f),Size);Arrive(timeline,n,4);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"exit and re-enter at beat after too-early contact");
            Reset(n);timeline.Advance(3.99,Input(),Size);timeline.Advance(4.01,Input(),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect&&Math.Abs(results[0].JudgedAt-3.99)<.000001,
                "confirmed first contact already inside uses observed time and never requires exit/re-entry");
            Reset(n);timeline.Advance(3.95,Input(.3f),Size);timeline.Advance(4.15,Input(.7f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect&&Math.Abs(results[0].JudgedAt-4)<.000001,
                "fast pass-through hits at entry even if next frame is outside and after Perfect window");
            Reset(n);timeline.Advance(3.95,Input(.3f,.65f),Size);timeline.Advance(4.15,Input(.7f,.65f),Size);
            Require(results.Count==0,"nearby sweep outside target never scores");
            Reset(n);timeline.Advance(3.99,Input(.38f),Size);timeline.Advance(4.01,Input(.42f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"touching outer part at correct time is Perfect");
            Reset(n);timeline.Advance(4.77,Input(.3f),Size);timeline.Advance(4.86,Input(.6f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"passing through center late does not become Perfect");
            float horizontal=NoteTimeline.ErrorRatio(n,new Vector2(.55f,.5f),Size);
            float vertical=NoteTimeline.ErrorRatio(n,new Vector2(.5f,.5f+40f/900),Size);
            Require(Mathf.Abs(horizontal-vertical)<.0001f,"contact radius uses pixels on non-square viewports");
            Reset(n);timeline.Advance(3.95,Input(.5f,.5f-96f/900),Size);timeline.Advance(4.05,Input(.5f,.5f-64f/900),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect&&Math.Abs(results[0].JudgedAt-4)<.000001,"vertical contact interpolates in pixel space");
            Reset(n);timeline.Advance(3,Input(.3f),Size);timeline.Advance(3,Input(),Size);
            Require(results.Count==0,"frozen clock does not turn cursor movement into arrival");
            timeline.Advance(4.5,Input(available:false),Size);Require(results.Count==0,"unavailable input is not a Miss");
            Reject(()=>timeline.Advance(double.NaN,Input(),Size),"nonfinite clock rejected");
            Reject(()=>timeline.Advance(2,Input(),Size),"backwards clock rejected");
            foreach(int interruption in new[]{0,1,2,3,4})
            {
                Reset(n);timeline.Advance(3.9,Input(.3f),Size);
                if(interruption==0) timeline.BreakInputHistory(); // pause, resume or calibration
                if(interruption==1) timeline.Advance(3.95,Input(available:false),Size);
                if(interruption==2) timeline.Advance(3.95,Input(float.NaN),Size); // no projected tip
                timeline.Advance(interruption==3?4.2:4,Input(.8f),interruption==4?new Vector2(400,450):Size);
                Require(results.Count==0,"no phantom arrival across input discontinuity "+interruption);
                double next=interruption==3?4.22:4.02;
                timeline.Advance(next,Input(),interruption==4?new Vector2(400,450):Size);
                Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"real contact recovers after discontinuity "+interruption);
            }
            Reset(n);timeline.Advance(4.60,Input(.2f),Size);
            timeline.BreakInputHistory();
            timeline.Advance(4.99,Input(),Size);
            Require(results.Count==1 && results[0].Grade==NoteGrade.Good && Math.Abs(results[0].JudgedAt-4.99)<.000001,
                "a fresh observed tip inside the circle is valid on the last eligible frame even after a long sample gap");
            var hidden=Note();hidden.appearTime=3.75f;Reset(hidden);Arrive(timeline,hidden,3.65);
            Require(results.Count==0,"contact before note appearance is ignored even within time window");
            timeline.Advance(3.77,Input(.42f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect&&Math.Abs(results[0].JudgedAt-3.75)<.000001,
                "target appearing around held tip scores at its first eligible visible time");
            Reset(n);timeline.Advance(4.85,Input(),Size);timeline.Advance(4.87,Input(),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"late first observed contact inside is graded by time");
            Reset(n);timeline.Advance(4.95,Input(.3f),Size);timeline.Advance(5.1,Input(.7f),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"fast sweep before deadline still counts when next frame is after deadline");
            Reset(n);n.x=.9f;Arrive(timeline,Note(),4);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"chart copied; caller cannot move active target");n.x=.5f;
            Reset(n);Reject(()=>timeline.QueueNote(Note()),"duplicate ids rejected");
            timeline.Advance(2,Input(),Size);
            Reject(()=>timeline.QueueNote(new NoteDefinition{id="late",appearTime=1,hitTime=5}),"past appearance rejected");
            timeline.QueueNote(new NoteDefinition{id="future",appearTime=5,hitTime=8.5f});Require(timeline.Entries.Count==2,"future timed-position scheduling");
            var invalid=Note();invalid.x=1.2f;Reject(()=>Chart(invalid).Validate(),"out-of-viewport position rejected");
            invalid=Note();invalid.hitTime=invalid.appearTime;Reject(()=>Chart(invalid).Validate(),"zero duration rejected");
            invalid=Note();invalid.radius=float.NaN;Reject(()=>Chart(invalid).Validate(),"NaN radius rejected");
            var invalidRules=Chart(Note());invalidRules.rules.normalGreatSeconds=.05f;
            Reject(()=>invalidRules.Validate(),"unordered arrival windows rejected");
            invalidRules=Chart(Note());invalidRules.rules.normalWindowSeconds=float.NaN;
            Reject(()=>invalidRules.Validate(),"nonfinite arrival window rejected");
            var custom=Chart(Note());custom.rules.normalPerfectSeconds=.05f;custom.rules.normalGreatSeconds=.1f;custom.rules.normalWindowSeconds=.2f;
            results.Clear();timeline.LoadChart(custom,"P1");Arrive(timeline,Note(),4.15);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"chart's custom timing windows are used");
            string legacy="{\"rules\":{\"perfectRadiusRatio\":0.4,\"greatRadiusRatio\":0.7,\"castPerfectSeconds\":0.08,\"castGreatSeconds\":0.14,\"castWindowSeconds\":0.22},\"notes\":[{\"id\":\"legacy\",\"appearTime\":0.5,\"hitTime\":4,\"x\":0.5,\"y\":0.5,\"radius\":0.1,\"kind\":0}]}";
            var legacyChart=JsonUtility.FromJson<NoteChart>(legacy);legacyChart.Validate();
            Require(Mathf.Abs(legacyChart.rules.normalPerfectSeconds-.3f)<.0001f&&Mathf.Abs(legacyChart.rules.normalWindowSeconds-1f)<.0001f,
                "old charts without timing fields receive the new defaults");
            var other=new NoteTimeline();other.LoadChart(Chart(Note()),"P2");
            Reset(Note());Arrive(timeline,Note(),4);other.Advance(5.001,Input(.9f),Size);
            Require(timeline.Entries[0].Grade==NoteGrade.Perfect&&other.Entries[0].Grade==NoteGrade.Miss,"players share chart/time but not judgement");
            Reset(Note(kind:NoteKind.Cast));timeline.Advance(2.99,Input(cast:true),Size);Require(results.Count==0,"a click before the shared early window cannot be banked");
            timeline.Advance(4,Input(.9f,cast:true),Size);Require(results.Count==0,"cast outside target does not hit");
            timeline.Advance(4.1,Input(cast:true),Size);Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"special uses the ordinary timing grade at the valid in-circle click");
            Reset(Note(kind:NoteKind.Cast));timeline.Advance(4,Input(.58f,cast:true),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"inside special target does not downgrade time grade by distance");
            Reset(Note(kind:NoteKind.Cast));timeline.Advance(5.001,Input(),Size);Require(results.Count==1&&results[0].Grade==NoteGrade.Miss,"unreleased special expires at the shared deadline");
            Reset(Note("a",4,NoteKind.Cast),Note("b",4,NoteKind.Cast));timeline.Advance(4,Input(cast:true),Size);
            Require(results.Count==1,"one button event cannot consume two overlapping cast notes");
            // Two visible normal targets must remain separately timed and separately judged.
            var first=new NoteDefinition{id="sweep-a",appearTime=.3f,hitTime=1.5f,x=.5f,y=.727f};
            var second=new NoteDefinition{id="sweep-b",appearTime=.9f,hitTime=2.1f,x=.618f,y=.713f};
            Reset(first,second);
            timeline.Advance(1.2,Input(first.x-.15f,first.y),Size);
            Require(results.Count==0 && NoteTimeline.ApproachProgress(first,1.2)>0 && NoteTimeline.ApproachProgress(second,1.2)>0,
                "overlapping approach circles do not judge on appearance");
            Arrive(timeline,first,first.hitTime);
            Require(results.Count==1 && results[0].NoteId==first.id && results[0].Grade==NoteGrade.Perfect && timeline.Entries[1].Grade==NoteGrade.Pending,
                "first beat never consumes the next visible target");
            Arrive(timeline,second,second.hitTime);
            Require(results.Count==2 && results[1].NoteId==second.id && results[1].Grade==NoteGrade.Perfect && timeline.Completed,
                "one wand can sweep through overlapping previews on successive beats");
            float maxSpacing=0,minSpacing=float.MaxValue;
            for(int i=1;i<chart.notes.Length;i++)
            {
                float spacing=Vector2.Scale(chart.notes[i].Position-chart.notes[i-1].Position,Size).magnitude;
                maxSpacing=Mathf.Max(maxSpacing,spacing);minSpacing=Mathf.Min(minSpacing,spacing);
            }
            if(validateLegacySpacing && !chart.rules.normalHitFromAppearance && !chart.rules.orderedHits)
                Require(maxSpacing<=180 && minSpacing>2*.026f*800,"legacy consecutive targets remain separate");
            Require(Array.TrueForAll(chart.notes,n=>Mathf.Abs(n.radius-chart.notes[0].radius)<.00001f),
                "all authored targets share the same radius");
            CheckApproachControls();
            CheckJudgementControls();
            CheckFirstNoteVisibility();
            CheckApproachFinish();
            CheckLateTargetVisual();
            ScoringChecks.Run();
            CheckMusicClock();
            Debug.Log("SHRINKING_NOTE_CHECKS_PASS: "+checks+" assertions; timing, held contact, frame crossing, input loss, two players, scheduling, cast, invalid charts, live shrink controls, next-round judgement settings, smooth approach finish, late target unwind and fade, scoring");
        }

        // AI辅助：分别检查两席在待机、首次倒计时、演奏、暂停续局和重新开局时的首圈可见性。
        private static void CheckFirstNoteVisibility()
        {
            var root=new GameObject("First note visibility check");
            root.SetActive(false);
            var game=root.AddComponent<ShrinkingNoteGame>();
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var type=typeof(ShrinkingNoteGame);
            var panels=(RectTransform[])type.GetField("panels",flags).GetValue(game);
            var cameras=(Camera[])type.GetField("cameras",flags).GetValue(game);
            var cursors=(MagicNoteGraphic[])type.GetField("cursors",flags).GetValue(game);
            void Tick() => type.GetMethod("LateUpdate",flags).Invoke(game,null);
            void Begin() => type.GetMethod("BeginRound",flags).Invoke(game,null);
            void CheckTargets(bool visible,string stage)
            {
                foreach(var panel in panels)
                {
                    var target=panel.Find("Note first");
                    Require((target!=null && target.gameObject.activeSelf)==visible,stage);
                }
            }
            try
            {
                for(int p=0;p<2;p++)
                {
                    var panel=new GameObject("Viewport",typeof(RectTransform));
                    panel.transform.SetParent(root.transform,false);
                    panels[p]=(RectTransform)panel.transform;
                    cameras[p]=panel.AddComponent<Camera>();
                    cursors[p]=(MagicNoteGraphic)type.GetMethod("CreateGraphic",flags).Invoke(game,new object[]{p,"Cursor"});
                }
                var first=Note("first",.4f);
                first.appearTime=0;
                game.LoadChart(Chart(first),new PracticeNoteClock());
                type.GetField("configured",flags).SetValue(game,true);
                type.GetField("mousePreview",flags).SetValue(game,true);
                Tick();CheckTargets(false,"no first target while waiting to start");
                Begin();Tick();CheckTargets(false,"no first target in opening countdown");
                type.GetField("countdownEnd",flags).SetValue(game,0d);
                Tick();CheckTargets(true,"a time-zero target appears at playback start");
                game.SetPaused(true);Tick();CheckTargets(true,"mid-song pause preserves the target");
                game.SetPaused(false);Tick();CheckTargets(true,"resume countdown preserves the target");
                Begin();Tick();CheckTargets(false,"restarting hides targets from the previous round");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
        }

        private static void CheckJudgementControls()
        {
            var obj=new GameObject("Judgement window controls check");obj.SetActive(false);
            var game=obj.AddComponent<ShrinkingNoteGame>();
            var authored=Chart(Note("normal"),Note("spell",6,NoteKind.Cast));
            foreach(var note in authored.notes) note.phraseId="controls";
            string original=JsonUtility.ToJson(authored);
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            try
            {
                game.LoadChart(authored,new PracticeNoteClock());
                var timelines=(NoteTimeline[])typeof(ShrinkingNoteGame).GetField("timelines",flags).GetValue(game);
                game.SetJudgementWindows(.1f,.2f,.4f);
                Require(game.JudgementWindows==new Vector3(.1f,.2f,.4f),"manual windows are staged for the next round");
                Arrive(timelines[0],Note(),3.75);
                Require(timelines[0].Entries[0].Grade==NoteGrade.Perfect && timelines[0].Entries[0].LateWindowSeconds==1,
                    "editing windows never changes a current round's grades or deadline");
                typeof(ShrinkingNoteGame).GetField("mousePreview",flags).SetValue(game,true);
                typeof(ShrinkingNoteGame).GetMethod("BeginRound",flags).Invoke(game,null);
                for(int p=0;p<2;p++)
                {
                    Arrive(timelines[p],Note(),3.85);
                    Require(timelines[p].Entries[0].Grade==NoteGrade.Great && timelines[p].Entries[0].LateWindowSeconds==.4f,
                        "next round applies custom thresholds and deadline for P"+(p+1));
                    timelines[p].Advance(6.1,Input(cast:true),Size);
                    Require(timelines[p].Entries[1].Grade==NoteGrade.Perfect&&timelines[p].Entries[1].LateWindowSeconds==.4f,"Cast notes share custom thresholds and deadline");
                }
                Reject(()=>game.SetJudgementWindows(float.NaN,.6f,1),"non-finite setting rejected");
                Reject(()=>game.SetJudgementWindows(.3f,.2f,1),"out-of-order windows rejected");
                Reject(()=>game.SetJudgementWindows(.3f,.3f,1),"empty Great interval rejected");
                Reject(()=>game.SetJudgementWindows(.3f,.6f,2.1f),"out-of-range Good window rejected");
                Require(game.JudgementWindows==new Vector3(.1f,.2f,.4f),"rejected edits leave the prior settings intact");
                game.SetJudgementWindows(.3f,.6f,2f);
                typeof(ShrinkingNoteGame).GetMethod("BeginRound",flags).Invoke(game,null);
                Require(timelines[0].Entries[0].Note.appearTime==2 && timelines[0].Entries[0].ApproachSeconds==.6f,
                    "longer early window shows its target early without slowing the approach ring");
                Arrive(timelines[0],Note(),2.2);
                Require(timelines[0].Entries[0].Grade==NoteGrade.Good,"custom Good window is used by real judgement logic");
                Require(JsonUtility.ToJson(authored)==original,"practice settings never rewrite the authored chart");
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }

        private static void CheckApproachControls()
        {
            var first=Note();
            var next=new NoteDefinition {id="next",appearTime=6,hitTime=7.2f,x=.7f,y=.5f};
            var authored=Chart(first,next);
            var timeline=new NoteTimeline();var results=new List<NoteJudgement>();timeline.Judged+=results.Add;
            timeline.LoadChart(authored,"P1",.8f);
            var a=timeline.Entries[0];var b=timeline.Entries[1];
            Require(Mathf.Abs(a.Note.appearTime-3f)<.0001f && a.Note.hitTime==4,"custom duration moves appearance, never the music beat");
            Require(Mathf.Abs(a.ApproachProgress(3.6)-.5f)<.0001f && a.ApproachProgress(4)==1,"custom shrink reaches target on beat");
            Require(first.appearTime==.5f && next.appearTime==6,"practice override does not rewrite authored chart");
            timeline.SetApproachSeconds(.4f,3.3);
            Require(a.ApproachSeconds==.8f && Mathf.Abs(b.ApproachSeconds-.4f)<.0001f,"live adjustment only affects upcoming targets");
            Require(Mathf.Abs(b.Note.appearTime-6.2f)<.0001f && b.ApproachProgress(6.6)==0 &&
                Mathf.Abs(b.ApproachProgress(7)-.5f)<.0001f && b.ApproachProgress(7.2)==1,"fast circle remains visible throughout early Good window");
            Arrive(timeline,first,4.8);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"speed adjustment does not shift late judgement window");
            timeline.SetApproachSeconds(2,5.8);
            Require(b.ApproachSeconds==.4f,"slowing down never backdates a future target into the visible past");
            var queued=new NoteDefinition{id="queued",appearTime=9,hitTime=10};timeline.QueueNote(queued);
            Require(timeline.Entries[2].ApproachSeconds==2 && timeline.Entries[2].Note.appearTime==8 &&
                queued.appearTime==9,"new queued targets use latest setting and preserve caller data");
            timeline.LoadChart(authored,"P1",.4f);results.Clear();Arrive(timeline,first,3.2);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Good,"fast preview still accepts early arrival before shrink begins");
            timeline.SetApproachSeconds(1.5f,4.5);
            Require(timeline.Entries[0].Grade==NoteGrade.Good && results.Count==1,"retuning does not revive or rescore completed targets");
            var shortIntro=Note("intro",.6f);shortIntro.appearTime=.1f;
            timeline.LoadChart(Chart(shortIntro),"P1",2);
            Require(timeline.Entries[0].Note.appearTime==0 && timeline.Entries[0].ApproachProgress(shortIntro.hitTime)==1,"short intro clamps appearance at song start");
            Reject(()=>timeline.SetApproachSeconds(float.NaN,0),"nonfinite shrink rejected");
            Reject(()=>timeline.SetApproachSeconds(0,0),"zero shrink rejected");
            Reject(()=>timeline.SetApproachSeconds(.8f,double.NaN),"invalid retune clock rejected");
            timeline.LoadChart(authored,"P1");
            Require(timeline.Entries[0].Note.appearTime==.5f && timeline.Entries[0].ApproachSeconds==3.5f,"core API can still play authored durations without practice override");
        }

        private static void CheckApproachFinish()
        {
            foreach(float duration in new[]{.4f,.8f,2f})
            {
                var note=Note();var timeline=new NoteTimeline();var results=new List<NoteJudgement>();
                timeline.Judged+=results.Add;timeline.LoadChart(Chart(note),"P1",duration);
                var entry=timeline.Entries[0];double beat=note.hitTime;
                float before=entry.ApproachTravel(beat-.01),at=entry.ApproachTravel(beat),after=entry.ApproachTravel(beat+.01);
                Require(before<at && after>at && Mathf.Abs((at-before)-(after-at))<.00001f,
                    "approach keeps its travel speed through beat: "+duration);
                Require(at==1 && entry.ApproachOpacity(beat)==1 && entry.ApproachOpacity(beat+.09)>.49f &&
                    entry.ApproachOpacity(beat+.09)<.51f && entry.ApproachOpacity(beat+.18)==0,
                    "approach fades continuously after coincidence: "+duration);
                Require(entry.ApproachOpacity(beat-1)==1 && entry.ApproachOpacity(beat+1)==0 &&
                    entry.Grade==NoteGrade.Pending,"visual fade does not judge or hide the target: "+duration);
                Arrive(timeline,note,beat+.8);
                Require(results.Count==1 && results[0].Grade==NoteGrade.Good,
                    "late hit still accepted after moving approach ring disappears: "+duration);
            }
        }

        private static void CheckLateTargetVisual()
        {
            var timeline=new NoteTimeline();timeline.LoadChart(Chart(Note()),"P1",.8f);
            var entry=timeline.Entries[0];var style=new NoteStyle();
            var obj=new GameObject("Late target mesh regression",typeof(RectTransform));obj.SetActive(false);
            var graphic=obj.AddComponent<MagicNoteGraphic>();
            var populate=typeof(MagicNoteGraphic).GetMethod("OnPopulateMesh",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.DeclaredOnly);
            (int count,int alpha) Capture(double time)
            {
                graphic.Present(40,entry.ApproachTravel(time),style,NoteKind.Normal,
                    approachAlpha:entry.ApproachOpacity(time),lateWindowProgress:entry.LateProgress(time));
                using(var mesh=new UnityEngine.UI.VertexHelper())
                {
                    populate.Invoke(graphic,new object[]{mesh});
                    int visible=0,maxAlpha=0;
                    for(int i=0;i<mesh.currentVertCount;i++)
                    {
                        UIVertex vertex=default;mesh.PopulateUIVertex(ref vertex,i);
                        if(vertex.color.a>0) visible++;
                        maxAlpha=Math.Max(maxAlpha,vertex.color.a);
                    }
                    return (visible,maxAlpha);
                }
            }
            try
            {
                var beat=Capture(4);var justAfter=Capture(4.05);var middle=Capture(4.5);
                var nearEnd=Capture(4.95);var end=Capture(5);
                Require(justAfter.count<beat.count && justAfter.alpha<beat.alpha,
                    "actual target mesh immediately unwinds and fades after the beat");
                Require(middle.count<justAfter.count && nearEnd.count<middle.count && nearEnd.count>0,
                    "late visual continuously recedes but still marks the hittable target");
                Require(middle.alpha<justAfter.alpha && nearEnd.alpha<middle.alpha && end.count==0,
                    "pending note fades out without holding a full bright ring then vanishing");
                Require(entry.TargetOpacity(3)==1 && entry.TargetOpacity(4)==1 && entry.TargetOpacity(4.5)==.5f,
                    "number fade follows the target rather than remaining as a static label");
                var results=new List<NoteJudgement>();timeline.Judged+=results.Add;Arrive(timeline,Note(),4.95);
                Require(results.Count==1 && results[0].Grade==NoteGrade.Good,
                    "nearly faded target still accepts late Good inside the one-second window");
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }

        private static void CheckMusicClock()
        {
            var obj=new GameObject("Note music clock check");
            var clip=AudioClip.Create("Clock samples",44100*4,1,44100,false);
            var source=obj.AddComponent<AudioSource>();source.clip=clip;
            double now=AudioSettings.dspTime;
            var clock=new MusicNoteClock(source,()=>now);
            try
            {
                clock.Reset();Require(clock.SongTime==0,"music reset begins paused at sample zero");
                clock.SetPaused(false);now+=.03;
                Require(clock.SongTime==0,"notes wait for scheduled audio start");
                now+=1.03;
                Require(Math.Abs(clock.SongTime-1)<.0001,"audio and chart share scheduled DSP anchor");
                clock.SetPaused(true);double saved=clock.SongTime;now+=5;
                Require(Math.Abs(clock.SongTime-saved)<.0001,"pause or disconnect freezes song clock");
                clock.SetPaused(false);now+=1.06;
                Require(Math.Abs(clock.SongTime-2)<.0001,"resume continues original song position without counting the pause");
                now+=10;Require(clock.SongTime==4,"song end clamps at final audio sample time");
                clock.Reset();Require(clock.SongTime==0 && source.timeSamples==0,"restart resets both music and chart time");
                clock.SetRoundEnd(3);
                Require(clock.Duration==4 && clock.RoundEnd==4,"a short judgement window preserves the complete track");
                clock.SetRoundEnd(6);
                clock.SetPaused(false);now+=4.56;
                Require(clock.Duration==4 && Math.Abs(clock.SongTime-4.5)<.0001,"late judgements run past the final audio sample");
                clock.SetPaused(true);now+=3;
                int pausedSample=source.timeSamples;
                Require(Math.Abs(clock.SongTime-4.5)<.0001,"pausing freezes the silent tail");
                clock.SetPaused(false);now+=.02;
                Require(Math.Abs(clock.SongTime-4.52)<.0001 && source.timeSamples==pausedSample && !source.isPlaying,
                    "resuming the silent tail neither seeks nor schedules a replay of the final sample");
                now+=4;Require(clock.SongTime==6,"silent clock stops at the configured round end");
                clock.Reset();Require(clock.SongTime==0 && clock.RoundEnd==6,"restarting the same chart preserves its late window");
            }
            finally {source.Stop();UnityEngine.Object.DestroyImmediate(obj);UnityEngine.Object.DestroyImmediate(clip);}
        }
    }
}
