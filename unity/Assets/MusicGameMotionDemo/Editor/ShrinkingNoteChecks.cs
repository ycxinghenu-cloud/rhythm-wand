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

        [MenuItem("Tools/Rhythm Wand/Verify Shrinking Notes")]
        public static void Run()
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
            Reset(n);timeline.Advance(3.99,Input(),Size);
            Require(results.Count==0,"early arrival is not early judgement");
            timeline.Advance(4,Input(),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Perfect,"hold inside until beat hits without button");
            timeline.Advance(4.1,Input(),Size);Require(results.Count==1,"one judgement per player/note");
            Reset(n);timeline.Advance(3.99,Input(.5f),Size);timeline.Advance(4.01,Input(.8f),Size);
            Require(results[0].Grade==NoteGrade.Miss,"cross-frame beat pose interpolated; earlier presence is not a hit");
            Reset(n);timeline.Advance(4,Input(.9f),Size);timeline.Advance(4.01,Input(),Size);
            Require(results.Count==1&&results[0].Grade==NoteGrade.Miss,"late arrival never rescues a judged miss");
            Reset(n);timeline.Advance(4,Input(.55f),Size);Require(results[0].Grade==NoteGrade.Great,"middle position band");
            Reset(n);timeline.Advance(4,Input(.58f),Size);Require(results[0].Grade==NoteGrade.Good,"outer position band");
            float horizontal=NoteTimeline.ErrorRatio(n,new Vector2(.55f,.5f),Size);
            float vertical=NoteTimeline.ErrorRatio(n,new Vector2(.5f,.5f+40f/900),Size);
            Require(Mathf.Abs(horizontal-vertical)<.0001f,"same pixel distance grades identically on non-square viewports");
            Reset(n);timeline.Advance(3,Input(),Size);timeline.Advance(3,Input(),Size);
            Require(results.Count==0,"frozen clock produces no judgement");
            timeline.Advance(4,Input(available:false),Size);Require(results.Count==0,"unavailable input is not a Miss");
            Reject(()=>timeline.Advance(double.NaN,Input(),Size),"nonfinite clock rejected");
            Reject(()=>timeline.Advance(2,Input(),Size),"backwards clock rejected");
            Reset(n);n.x=.9f;timeline.Advance(4,Input(),Size);Require(results[0].Grade==NoteGrade.Perfect,"chart copied; callers cannot silently move active targets");n.x=.5f;
            Reset(n);Reject(()=>timeline.QueueNote(Note()),"duplicate ids rejected");
            timeline.Advance(2,Input(),Size);
            Reject(()=>timeline.QueueNote(new NoteDefinition{id="late",appearTime=1,hitTime=5}),"past appearance rejected");
            timeline.QueueNote(new NoteDefinition{id="future",appearTime=5,hitTime=8.5f});Require(timeline.Entries.Count==2,"future timed-position scheduling");
            var invalid=Note();invalid.x=1.2f;Reject(()=>Chart(invalid).Validate(),"out-of-viewport position rejected");
            invalid=Note();invalid.hitTime=invalid.appearTime;Reject(()=>Chart(invalid).Validate(),"zero duration rejected");
            invalid=Note();invalid.radius=float.NaN;Reject(()=>Chart(invalid).Validate(),"NaN radius rejected");
            var other=new NoteTimeline();other.LoadChart(Chart(Note()),"P2");
            Reset(Note());timeline.Advance(4,Input(),Size);other.Advance(4,Input(.9f),Size);
            Require(timeline.Entries[0].Grade==NoteGrade.Perfect&&other.Entries[0].Grade==NoteGrade.Miss,"players share chart/time but not judgement");
            Reset(Note(kind:NoteKind.Cast));timeline.Advance(3,Input(cast:true),Size);Require(results.Count==0,"cast at appearance does not hit");
            timeline.Advance(4,Input(.9f,cast:true),Size);Require(results.Count==0,"cast outside target does not hit");
            timeline.Advance(4.1,Input(cast:true),Size);Require(results.Count==1&&results[0].Grade==NoteGrade.Great,"special grade uses worse of position and time");
            Reset(Note(kind:NoteKind.Cast));timeline.Advance(4.3,Input(),Size);Require(results.Count==1&&results[0].Grade==NoteGrade.Miss,"unreleased special expires once");
            Reset(Note("a",4,NoteKind.Cast),Note("b",4,NoteKind.Cast));timeline.Advance(4,Input(cast:true),Size);
            Require(results.Count==1,"one button event cannot consume two overlapping cast notes");
            // Two visible normal targets must remain separately timed and separately judged.
            var first=new NoteDefinition{id="sweep-a",appearTime=.3f,hitTime=1.5f,x=.5f,y=.727f};
            var second=new NoteDefinition{id="sweep-b",appearTime=.9f,hitTime=2.1f,x=.618f,y=.713f};
            Reset(first,second);
            timeline.Advance(1.2,Input(first.x,first.y),Size);
            Require(results.Count==0 && NoteTimeline.ApproachProgress(first,1.2)>0 && NoteTimeline.ApproachProgress(second,1.2)>0,
                "overlapping approach circles do not judge on appearance");
            timeline.Advance(first.hitTime,Input(first.x,first.y),Size);
            Require(results.Count==1 && results[0].NoteId==first.id && results[0].Grade==NoteGrade.Perfect && timeline.Entries[1].Grade==NoteGrade.Pending,
                "first beat never consumes the next visible target");
            timeline.Advance(second.hitTime,Input(second.x,second.y),Size);
            Require(results.Count==2 && results[1].NoteId==second.id && results[1].Grade==NoteGrade.Perfect && timeline.Completed,
                "one wand can sweep through overlapping previews on successive beats");
            CheckMusicClock();
            Debug.Log("SHRINKING_NOTE_CHECKS_PASS: "+checks+" assertions; timing, placement, grading, frame crossing, input loss, two players, scheduling, cast, invalid charts");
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
            }
            finally {source.Stop();UnityEngine.Object.DestroyImmediate(obj);UnityEngine.Object.DestroyImmediate(clip);}
        }
    }
}
