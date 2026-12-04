#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using MusicGame.MotionDemo.Notes;
using RhythmWand.GameplayVFX;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class DenseChartChecks
    {
        private static int checks;
        private static void Require(bool value,string message)
        {checks++;if(!value)throw new Exception("DENSE CHART CHECK FAILED: "+message);}
        private static NoteDefinition N(string id,float time,float x=.5f) => new NoteDefinition {
            id=id,appearTime=time-1.6f,hitTime=time,x=x,y=.5f,radius=.034f
        };
        private static NoteRules Rules() => new NoteRules {
            orderedHits=true,earlyHitLimitSeconds=.065f,normalPerfectSeconds=.15f,
            normalGreatSeconds=.25f,normalWindowSeconds=.45f,castPerfectSeconds=.15f,
            castGreatSeconds=.25f,castWindowSeconds=.45f
        };
        public static int RunLogic()
        {
            checks=0;
            var a=N("a",3);var b=N("b",3.3f,.52f);
            var chart=new NoteChart{rules=Rules(),notes=new[]{a,b}};
            var t=new NoteTimeline();t.LoadChart(chart,"P1");var size=new Vector2(800,900);
            var overlap=new NoteInput(new Vector2(.51f,.5f),true);
            t.Advance(2.8,overlap,size);t.Advance(3,overlap,size);
            Require(t.JudgedCount==1,"overlapping targets cannot be consumed in one sample");
            t.Advance(3.02,overlap,size);Require(t.JudgedCount==1,"second target waits for its own beat gate");
            t.Advance(3.24,overlap,size);
            Require(t.JudgedCount==2 && t.Entries[1].JudgedAt>=b.hitTime-.06501,"held overlap judges second target only near its beat");
            t.LoadChart(chart,"P1");
            t.Advance(2.99,new NoteInput(Vector2.zero,true),size);
            t.Advance(3.31,new NoteInput(b.Position,true),size);
            t.Advance(3.32,new NoteInput(b.Position,true),size);
            Require(t.Entries[0].Grade==NoteGrade.Miss && t.Entries[1].Grade!=NoteGrade.Miss && t.Completed,
                "one missed target cannot block the next target until the old full late window");
            CheckOrderedCrossings();
            foreach(BurstDamageTier tier in Enum.GetValues(typeof(BurstDamageTier)))
            {
                var n=N("tier",3);n.beamTier=tier.ToString();
                Require(NoteSpellDifficulty.ResolveTier(n,NoteGrade.Perfect)==tier,"Perfect retains authored difficulty color");
                Require((int)NoteSpellDifficulty.ResolveTier(n,NoteGrade.Great)==Math.Max(0,(int)tier-1),"Great reduces one color tier");
                Require((int)NoteSpellDifficulty.ResolveTier(n,NoteGrade.Good)==Math.Max(0,(int)tier-2),"Good reduces two tiers");
            }
            Require(NoteSpellDifficulty.ResolveTier(a,NoteGrade.Perfect)==BurstDamageTier.White &&
                NoteSpellDifficulty.ResolveTier(a,NoteGrade.Good)==BurstDamageTier.Magenta,"unspecified tiers preserve legacy feedback");
            foreach(string bad in new[]{"purple","-1","4"}) {
                var n=N("bad",3);n.beamTier=bad;bool rejected=false;
                try{NoteChart.ValidateNote(n);}catch(ArgumentException){rejected=true;}
                Require(rejected,"invalid authored beam tier rejected");
            }
            return checks;
        }

        private static void CheckOrderedCrossings()
        {
            // Positions and beats from adjacent Hedwig notes he-0040 and he-0041.
            var first = N("first", 27.8619f);
            var second = N("second", 28.2410f, .50173f);
            second.y = .55658f;
            var chart = new NoteChart { rules = Rules(), notes = new[] { first, second } };
            var size = new Vector2(900, 900);
            var timeline = new NoteTimeline();
            NoteInput Point(float x, float y) => new NoteInput(new Vector2(x, y), true);
            var left = Point(second.x - .05f, second.y);
            var right = Point(second.x + .05f, second.y);
            foreach (double sweepStart in new[] {28.231, 28.19})
            {
                timeline.LoadChart(chart, "P1");
                timeline.Advance(sweepStart, left, size);
                timeline.Advance(sweepStart + .020, right, size);
                timeline.Advance(28.30, right, size);
                Require(timeline.Entries[0].Grade == NoteGrade.Miss &&
                    timeline.Entries[1].Grade == NoteGrade.Perfect,
                    "a missed predecessor preserves the next circle's actual in-window crossing");
                double expected = sweepStart + .020 * (.05 - second.radius) / .10;
                Require(Math.Abs(timeline.Entries[1].JudgedAt - expected) < .00001,
                    "grade uses first physical contact, including when the previous note expires later");
            }

            // Crossing the second circle and only then hitting the first is out of order.
            timeline.LoadChart(chart, "P1");
            timeline.Advance(28.18, left, size);
            timeline.Advance(28.20, right, size);
            timeline.Advance(28.23, Point(right.Position.x, first.y), size);
            timeline.Advance(28.235, Point(first.x, first.y), size);
            timeline.Advance(28.8, Point(first.x, first.y), size);
            Require(timeline.Entries[0].Grade != NoteGrade.Miss && timeline.Entries[0].Grade != NoteGrade.Pending &&
                timeline.Entries[1].Grade == NoteGrade.Miss,
                "contact preceding a successful earlier note cannot be reused out of order");
        }

        public static int CheckChart(NoteChart chart,string name,Action<string> report=null)
        {
            chart.Validate();
            Require(chart.rules.orderedHits && chart.rules.earlyHitLimitSeconds>0,"dense chart enables beat gates and ordering");
            var notes=new List<NoteDefinition>(chart.notes);notes.Sort((a,b)=>a.hitTime.CompareTo(b.hitTime));
            var byId=new Dictionary<string,NoteDefinition>();int casts=0,climax=0,links=0,overlaps=0,calmJumps=0,climaxJumps=0;
            var gestures=new Dictionary<string,List<NoteDefinition>>();
            for(int i=0;i<notes.Count;i++) {
                var note=notes[i];byId.Add(note.id,note);
                Require(note.SpellEffect==SpellVfxId.RuneBeam || note.SpellEffect==SpellVfxId.FireZone,"authored chart contains no shield/heal calls");
                Require(note.action==NoteAction.PhaseDefault,"two gameplay modes are selected exclusively by sections");
                Require(!string.IsNullOrEmpty(note.phraseId),"every target belongs to an authored gesture");
                Require(note.x>=.14f && note.x<=.86f && note.y>=.15f && note.y<=.85f,"target keeps a playable screen margin");
                if(!gestures.ContainsKey(note.phraseId))gestures.Add(note.phraseId,new List<NoteDefinition>());
                gestures[note.phraseId].Add(note);
                bool high=false;
                foreach(var section in chart.spellSections)if(section.startTime<=note.hitTime)high=section.phase=="climax";
                if(high){climax++;Require(note.kind==NoteKind.Normal,"climax uses ordinary notes without forced phone clicks");}
                else if(note.kind==NoteKind.Cast){casts++;Require(note.x==.5f && note.y==.5f,"calm gesture ends at central button");}
                Require(!note.AuthoredBeamTier.HasValue,"authored chart leaves beam quality to gameplay performance");
                if(i>0 && notes[i-1].phraseId==note.phraseId) {
                    links++;
                    var delta=Vector2.Scale(note.Position-notes[i-1].Position,new Vector2(16f/9,1));
                    if(delta.magnitude<note.radius+notes[i-1].radius)overlaps++;
                    float dt=note.hitTime-notes[i-1].hitTime;
                    if(delta.magnitude>=.2f && dt<=.6f){if(high)climaxJumps++;else calmJumps++;}
                }
                if(i>0)foreach(var aspect in new[]{new Vector2(16f/9,1),new Vector2(1,9f/8)})
                    Require(Vector2.Scale(note.Position-notes[i-1].Position,aspect).magnitude/(note.hitTime-notes[i-1].hitTime)<=1.9f,
                        "stroke and phrase transitions keep bounded centre-to-centre speed");
            }
            Require(casts>0 && climax>0,"calm Cast phrases and climax per-note spells are present");
            Require(links>0 && overlaps/(float)links<.45f,"wide travelling strokes replace uniformly packed circles");
            Require(calmJumps>0 && climaxJumps>0,"both phases include quick long-distance accents");
            foreach(var gesture in gestures.Values) {
                Vector2 min=gesture[0].Position,max=min;
                foreach(var n in gesture){min=Vector2.Min(min,n.Position);max=Vector2.Max(max,n.Position);}
                Require(Mathf.Max(max.x-min.x,max.y-min.y)>=.30f,"each gesture leaves the small central region");
            }
            // The quieter Christmas arrangement intentionally uses fewer attacks.
            int minimumNotes=name=="Hedwig"?600:name=="Harry"?480:270;
            Require(notes.Count>=minimumNotes,"authored attack density retained");
            foreach(var size in new[]{new Vector2(1600,900),new Vector2(800,900)})
            foreach(float lead in new[]{.4f,1.6f})
            foreach(int fps in new[]{30,120})
            {
                var timeline=new NoteTimeline();timeline.LoadChart(chart,"P1",lead);
                var scoring=new PlayerScoringSession();
                scoring.BeginRound("dense","P1",chart);
                timeline.Judged+=result=>scoring.Submit("dense",result);
                int segment=0,press=0,emitted=0;
                var sounded = new HashSet<string>();
                timeline.HitWithoutSpell += result => Require(sounded.Add(result.NoteId), "one closed hat per non-casting hit");
                timeline.SpellCast+=(result,spell)=>{
                    var source=byId[result.NoteId];
                    Require(sounded.Add(result.NoteId), "spell sound is never layered with a closed hat");
                    Require(spell==source.SpellEffect,"cast event retains authored beam/fire choice");emitted++;
                };
                double end=notes[notes.Count-1].hitTime+1;
                for(int frame=0;frame<=(int)(end*fps);frame++) {
                    double time=frame/(double)fps;
                    while(segment<notes.Count-2 && time>notes[segment+1].hitTime)segment++;
                    var a=notes[segment];var b=notes[segment+1];
                    float progress=(float)((time-a.hitTime)/Math.Max(.000001,b.hitTime-a.hitTime));
                    if(b.hitTime-a.hitTime>.8)progress=(float)((time-b.hitTime+.65)/.65);
                    var point=Vector2.Lerp(a.Position,b.Position,Mathf.Clamp01(progress));
                    bool clicked=false;
                    while(press<notes.Count && notes[press].hitTime<=time) {if(notes[press].kind==NoteKind.Cast)clicked=true;press++;}
                    timeline.Advance(time,new NoteInput(point,true,clicked),size);
                }
                var missed=new List<string>();double earliest=0;
                foreach(var entry in timeline.Entries) {
                    if(entry.Grade==NoteGrade.Miss)missed.Add(entry.Note.id);
                    if(entry.Note.kind==NoteKind.Normal)earliest=Math.Max(earliest,entry.Note.hitTime-entry.JudgedAt);
                }
                Require(missed.Count==0,name+" ideal path misses: "+string.Join(",",missed));
                Require(timeline.JudgedCount==notes.Count,"each target judges once on ideal trajectory");
                var score=scoring.EndRound(true).Snapshot;
                Require(score.Completed && score.Hits==notes.Count && score.TotalScore>0,
                    name+" ideal path scores each note and completes the round");
                Require(sounded.Count == notes.Count, "every successful note gets exactly one cue");
                Require(emitted==casts+climax,"exactly one spell per successful central Cast or climax note");
                Require(earliest<=chart.rules.earlyHitLimitSeconds+.0001,"overlap cannot eat future beats");
                report?.Invoke($"DENSE PATH PASS: {name}, {size.x}x{size.y}, lead={lead}, fps={fps}, {notes.Count} hits / {emitted} spells");
            }
            return checks;
        }

        [MenuItem("MusicGame/Checks/Dense Charts and Beam Difficulty")]
        public static void Run()
        {
            RunLogic();
            foreach(var song in new[]{NoteSongCatalog.Hedwig,NoteSongCatalog.Harry,NoteSongCatalog.Christmas}) {
                var chart=JsonUtility.FromJson<NoteChart>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"Notes",NoteSongCatalog.ChartFile(song))));
                CheckChart(chart,song==NoteSongCatalog.Hedwig?"Hedwig":song==NoteSongCatalog.Harry?"Harry":"Christmas",message=>Debug.Log(message));
                var audio=Resources.Load<AudioClip>(chart.musicResource);
                Require(audio!=null,"chart audio resource imports successfully");
                foreach(var note in chart.notes)Require(note.hitTime+2+chart.style.feedbackSeconds<audio.length,"player timing settings fit within audio tail");
            }
            Debug.Log("DENSE CHART CHECKS PASS: "+checks+" assertions");
        }
    }
}
#endif
