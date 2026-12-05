#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class WideSwingTrialChecks
    {
        private static int checks;
        private static void Require(bool condition,string message)
        {checks++;if(!condition)throw new Exception("WIDE SWING CHECK FAILED: "+message);}

        [MenuItem("MusicGame/Checks/Hedwig Wide Swing Trial")]
        public static void Run()
        {
            checks=0;
            var chart=JsonUtility.FromJson<NoteChart>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,
                "Notes",NoteSongCatalog.ChartFile(NoteSongCatalog.HedwigSwingTrial))));
            chart.Validate();
            var audio=Resources.Load<AudioClip>(chart.musicResource);
            Require(audio && Math.Abs(audio.length-28.3)<.06,"cropped music imports with exact short duration");
            var notes=new List<NoteDefinition>(chart.notes);notes.Sort((a,b)=>a.hitTime.CompareTo(b.hitTime));
            var positions=new HashSet<Vector2>();int casts=0,high=0;var speeds=new List<float>();
            Vector2 minimum=Vector2.one,maximum=Vector2.zero;
            var groups=new Dictionary<string,List<NoteDefinition>>();
            foreach(var note in notes) {
                positions.Add(note.Position);minimum=Vector2.Min(minimum,note.Position);maximum=Vector2.Max(maximum,note.Position);
                var target=chart.style.Layout.CopyForPlay(note);
                Require(Mathf.Approximately(target.radius,.068f),"trial uses the main chart's radius at 100%");
                Require(target.y-target.radius>.155f && target.y+target.radius<.80f,"target clears bottom controls and top HUD");
                Require(note.hitTime+2+chart.style.feedbackSeconds<audio.length,"long player timing windows fit within the clip");
                if(!groups.ContainsKey(note.phraseId))groups.Add(note.phraseId,new List<NoteDefinition>());
                groups[note.phraseId].Add(note);
                bool climax=false;foreach(var section in chart.spellSections)if(section.startTime<=note.hitTime)climax=section.phase=="climax";
                if(climax){high++;Require(note.kind==NoteKind.Normal,"climax uses key poses without phone click");}
                if(note.kind==NoteKind.Cast){casts++;Require(note.Position==new Vector2(.5f,.5f),"calm finishes at central release");}
            }
            Require(positions.Count>=notes.Count-2,"positions vary across the view rather than repeating a fixed small set");
            Require(maximum.x-minimum.x>=.65f && maximum.y-minimum.y>=.42f,"global coverage supports broad horizontal and diagonal strokes");
            foreach(var group in groups.Values) {
                Vector2 low=group[0].Position,upper=low;
                foreach(var note in group){low=Vector2.Min(low,note.Position);upper=Vector2.Max(upper,note.Position);}
                Require(upper.x-low.x>=.55f,"every action spans at least 55 percent of player viewport width");
            }
            for(int i=1;i<notes.Count;i++)speeds.Add(Vector2.Scale(notes[i].Position-notes[i-1].Position,new Vector2(16f/9,1)).magnitude/
                (notes[i].hitTime-notes[i-1].hitTime));
            speeds.Sort();Require(speeds[speeds.Count/2]>.55f && speeds[speeds.Count-1]<2,"fast major strokes with bounded peak speed");

            foreach(var size in new[]{new Vector2(1600,900),new Vector2(800,900)})
            foreach(float lead in new[]{.4f,NoteRules.DefaultApproachSeconds,1.2f})
            foreach(int fps in new[]{30,60,120}) {
                var timeline=new NoteTimeline();timeline.LoadChart(chart,"P1",lead);
                var scoring=new PlayerScoringSession();scoring.BeginRound("trial","P1",chart);
                timeline.Judged+=result=>scoring.Submit("trial",result);
                int segment=0,press=0,spells=0;
                scoring.SpellResolved+=r=>{if(r.Success)spells++;};
                for(int frame=0;frame<Math.Ceiling(audio.length*fps);frame++) {
                    double time=frame/(double)fps;
                    while(segment<notes.Count-2 && time>notes[segment+1].hitTime)segment++;
                    var a=notes[segment];var b=notes[segment+1];
                    float t=(float)((time-a.hitTime)/(b.hitTime-a.hitTime));
                    var point=Vector2.Lerp(a.Position,b.Position,Mathf.Clamp01(t));
                    bool clicked=false;
                    while(press<notes.Count && notes[press].hitTime<=time){if(notes[press].kind==NoteKind.Cast)clicked=true;press++;}
                    timeline.Advance(time,new NoteInput(point,true,clicked),size);
                }
                var result=scoring.EndRound(true).Snapshot;
                Require(timeline.Completed && result.Hits==notes.Count && result.Miss==0,"all key poses reachable at "+size+" / "+fps+" FPS / "+lead+" lead");
                Require(spells==casts+high,"exactly one spell for successful Cast or climax pose");
            }
            // A fast sweep still counts near the edge of the larger circle.
            foreach(var size in new[]{new Vector2(1600,900),new Vector2(800,900)}) {
                var n=new NoteDefinition{id="forgiving",appearTime=1,hitTime=2,x=.5f,y=.5f,radius=.034f};
                var loose=new NoteChart{rules=chart.rules.Copy(),style=chart.style,notes=new[]{n}};
                var timeline=new NoteTimeline();timeline.LoadChart(loose,"P1");
                float y=.5f+.062f*Mathf.Min(size.x,size.y)/size.y;
                timeline.Advance(1.95,new NoteInput(new Vector2(.35f,y),true),size);
                timeline.Advance(2.05,new NoteInput(new Vector2(.65f,y),true),size);
                Require(timeline.Completed && timeline.Entries[0].Grade==NoteGrade.Perfect,"fast off-centre pass is judged without precise tracing");
                timeline.LoadChart(loose,"P1");
                y=.5f+.075f*Mathf.Min(size.x,size.y)/size.y;
                timeline.Advance(1.95,new NoteInput(new Vector2(.35f,y),true),size);
                timeline.Advance(2.05,new NoteInput(new Vector2(.65f,y),true),size);
                Require(timeline.JudgedCount==0,"a sweep clearly outside the broad region is still rejected");
            }
            Debug.Log("WIDE SWING TRIAL CHECKS PASS: "+checks+" assertions / "+notes.Count+" key poses / 28.3 sec");
        }
    }
}
#endif
