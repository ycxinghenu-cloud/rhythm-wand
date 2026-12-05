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
            CheckNoteSizeSetting();
            CheckEarlyAndLateGrades();
            var a=N("a",3);var b=N("b",3.3f,.52f);
            var chart=new NoteChart{rules=Rules(),notes=new[]{a,b}};
            var t=new NoteTimeline();t.LoadChart(chart,"P1");var size=new Vector2(800,900);
            var overlap=new NoteInput(new Vector2(.51f,.5f),true);
            t.Advance(2.8,overlap,size);t.Advance(3,overlap,size);
            Require(t.JudgedCount==1,"overlapping targets cannot be consumed in one sample");
            t.Advance(3.02,overlap,size);Require(t.JudgedCount==1,"second target waits for its own beat gate");
            t.Advance(3.24,overlap,size);
            Require(t.JudgedCount==2 && t.Entries[1].JudgedAt>=b.hitTime-.06501,"held overlap judges second target only near its beat");
            var distinct=N("distinct",3.3f,.75f);
            t.LoadChart(new NoteChart{rules=Rules(),notes=new[]{a,distinct}},"P1");
            t.Advance(2.99,new NoteInput(Vector2.zero,true),size);
            t.Advance(3.31,new NoteInput(distinct.Position,true),size);
            Require(t.Entries[0].Grade==NoteGrade.Pending && t.Entries[1].Grade==NoteGrade.Perfect,
                "a contact in the new circle is graded immediately while an earlier one is unresolved");
            t.Advance(3.46,new NoteInput(distinct.Position,true),size);
            Require(t.Entries[0].Grade==NoteGrade.Miss && t.Completed,
                "untouched circle expires at its own deadline");
            CheckOrderedCrossings();
            CheckVisibleFirstContact();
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
                timeline.Advance(28.32, right, size);
                Require(timeline.Entries[0].Grade == NoteGrade.Miss &&
                    timeline.Entries[1].Grade == NoteGrade.Perfect,
                    "a missed predecessor preserves the next circle's actual in-window crossing");
                double expected = sweepStart + .020 * (.05 - second.radius) / .10;
                Require(Math.Abs(timeline.Entries[1].JudgedAt - expected) < .00001,
                    "grade uses first physical contact, including when the previous note expires later");
            }

            // Two distinct physical contacts inside their own windows both count.
            timeline.LoadChart(chart, "P1");
            timeline.Advance(28.18, left, size);
            timeline.Advance(28.20, right, size);
            timeline.Advance(28.23, Point(right.Position.x, first.y), size);
            timeline.Advance(28.235, Point(first.x, first.y), size);
            timeline.Advance(28.8, Point(first.x, first.y), size);
            Require(timeline.Entries[0].Grade != NoteGrade.Miss && timeline.Entries[0].Grade != NoteGrade.Pending &&
                timeline.Entries[1].Grade == NoteGrade.Perfect,
                "a late hit on the first circle does not erase prior valid contact with the second");

            var same=new NoteChart{rules=Rules(),notes=new[]{N("a",3),N("b",3),N("c",3)}};
            timeline.LoadChart(same,"P1");
            timeline.Advance(3,Point(.5f,.5f),size);
            Require(timeline.JudgedCount==1,"a single observed contact cannot clear a stack of ordered targets");

            var older=N("older",3);var nearer=N("nearer",3.25f);
            older.kind=nearer.kind=NoteKind.Cast;
            timeline.LoadChart(new NoteChart{rules=Rules(),notes=new[]{older,nearer}},"P1");
            timeline.Advance(3.25,new NoteInput(nearer.Position,true,true),size);
            Require(timeline.JudgedCount==1 && timeline.Entries[1].Grade==NoteGrade.Perfect,
                "one press over two valid Casts goes to the nearest beat");
            timeline.Advance(3.32,new NoteInput(older.Position,true,true),size);
            Require(timeline.JudgedCount==2 && timeline.Entries[0].Grade==NoteGrade.Good,
                "a second press inside the older circle's late window still counts after the next beat");
            timeline.LoadChart(new NoteChart{rules=Rules(),notes=new[]{older,nearer}},"P1");
            timeline.Advance(3.23,new NoteInput(nearer.Position,true,true),size);
            timeline.Advance(3.23,new NoteInput(older.Position,true,true),size);
            Require(timeline.JudgedCount==2 && timeline.Entries[1].Grade==NoteGrade.Perfect &&
                timeline.Entries[0].Grade==NoteGrade.Great,"two distinct presses delivered in one frame can hit two Casts");
        }

        private static void CheckVisibleFirstContact()
        {
            // Old gates must not delay first contact on a chart that explicitly
            // opts into grading each target from its first visible instant.
            var rules = Rules();
            rules.normalHitFromAppearance = true;
            var a = N("a", 10);
            var b = N("b", 10);
            var cast = N("cast", 10);
            cast.kind = NoteKind.Cast;
            var track = new NoteTimeline();
            var chart = new NoteChart { rules = rules, notes = new[] { a, b, cast } };
            var size = new Vector2(900, 900);
            var inside = new NoteInput(a.Position, true);
            var press = new NoteInput(a.Position, true, true);
            var left = new NoteInput(a.Position + Vector2.left * .1f, true);
            var right = new NoteInput(a.Position + Vector2.right * .1f, true);

            track.LoadChart(chart, "P1", .8f);
            track.Advance(9.0, left, size);
            track.Advance(9.1, right, size);
            Require(track.JudgedCount == 0, "crossing before both circles appear scores nothing");
            track.Advance(9.18, inside, size);
            track.Advance(9.23, inside, size);
            double appears = track.Entries[0].Note.appearTime;
            for (int i = 0; i < 2; i++)
                Require(track.Entries[i].Grade == NoteGrade.Good && Math.Abs(track.Entries[i].JudgedAt - appears) < .00001,
                    "each ordinary circle appearing on a held tip scores at appearance");
            Require(track.JudgedCount == 2, "holding inside a visible Cast does not release it");
            track.Advance(10, inside, size);
            Require(track.JudgedCount == 2 && track.Entries[0].Grade == NoteGrade.Good, "holding does not regrade or cast");
            track.Advance(10, press, size);
            Require(track.Entries[2].Grade == NoteGrade.Perfect && track.Entries[2].JudgedAt == 10,
                "Cast grades the later in-circle press, independently of the original time of entry");

            track.LoadChart(chart, "P1", .8f);
            track.Advance(9.3, left, size);
            track.Advance(9.4, right, size);
            double firstEntry = 9.3 + .1 * (.1 - a.radius) / .2;
            for (int i = 0; i < 2; i++)
                Require(track.Entries[i].Grade == NoteGrade.Good && Math.Abs(track.Entries[i].JudgedAt - firstEntry) < .00001,
                    "a fast early swing through stacked targets grades both at their first entry");
            track.LoadChart(chart, "P1", .8f);
            track.Advance(10.451, inside, size);
            Require(track.Entries[0].Grade == NoteGrade.Miss, "first entry after the late deadline still misses");
        }

        private static void CheckEarlyAndLateGrades()
        {
            var note = N("contact", 10);
            var rules = Rules();
            rules.normalHitFromAppearance = true;
            var chart = new NoteChart { rules = rules, notes = new[] { note } };
            var track = new NoteTimeline();
            var size = new Vector2(900, 900);
            void Expect(double offset, NoteGrade expected, bool pressed = false)
            {
                track.LoadChart(chart, "P1", .8f);
                track.Advance(note.hitTime + offset, new NoteInput(note.Position, true, pressed), size);
                Require(track.Entries[0].Grade == expected,
                    $"{note.kind} first contact at {offset:+0.000;-0.000;0} seconds should be {expected}");
            }

            rules.normalEarlyPerfectSeconds = .10f;
            rules.normalEarlyGreatSeconds = .20f;
            foreach (var kind in new[]{NoteKind.Normal, NoteKind.Cast})
            {
                note.kind = kind;
                bool press = kind == NoteKind.Cast;
                rules.normalHitFromAppearance = true;
                rules.normalUseEarlyWindows = false;
                rules.normalAllEarlyPerfect = false;
                rules.normalPerfectSeconds = .15f;
                rules.normalGreatSeconds = .25f;
                rules.normalWindowSeconds = .45f;
                Expect(-.25, NoteGrade.Great, press);
                Expect(.25, NoteGrade.Great, press);

                rules.normalUseEarlyWindows = true;
                rules.normalPerfectSeconds = 0;
                rules.normalGreatSeconds = .50f;
                rules.normalWindowSeconds = 2f;
                Expect(-.25, NoteGrade.Good, press);
                Expect(-.20, NoteGrade.Great, press);
                Expect(-.10, NoteGrade.Perfect, press);
                rules.normalAllEarlyPerfect = true;
                Expect(-.81, NoteGrade.Pending, press);
                Expect(-.80, NoteGrade.Perfect, press);
                Expect(0, NoteGrade.Perfect, press);
                Expect(.01, NoteGrade.Great, press);
                Expect(.50, NoteGrade.Great, press);
                Expect(2, NoteGrade.Good, press);
                Expect(2.01, NoteGrade.Miss, press);
                Require(Math.Abs(track.Entries[0].Note.appearTime - 9.2) < .00001 &&
                    track.Entries[0].LateWindowSeconds == 2, "both target types use the same visual onset and expiry");

                rules.normalHitFromAppearance = false;
                Expect(-.066, NoteGrade.Pending, press);
                Expect(-.064, NoteGrade.Perfect, press);
            }
        }

        private static void CheckNoteSizeSetting()
        {
            var normal=N("normal",3);
            var cast=N("cast",5);
            cast.kind=NoteKind.Cast;
            var chart=new NoteChart {style=new NoteStyle {radiusScale=2},rules=Rules(),notes=new[]{normal}};
            var track=new NoteTimeline();
            foreach(var size in new[]{new Vector2(1600,900),new Vector2(800,900)})
            foreach(float scale in new[]{.5f,1f,1.5f,1f})
            {
                track.LoadChart(chart,"P1",noteSizeScale:scale);
                track.QueueNote(cast);
                float expected=normal.radius*2*scale;
                foreach(var entry in track.Entries)
                {
                    var note=entry.Note;
                    float pixels=expected*Mathf.Min(size.x,size.y);
                    Vector2 rim=note.Position+Vector2.right*(pixels/size.x);
                    Require(Mathf.Approximately(note.radius,expected) &&
                        Mathf.Abs(NoteTimeline.ErrorRatio(note,rim,size)-1)<.0001f,
                        "size setting scales the displayed radius and hit area of loaded and queued notes once");
                }
                var tip=normal.Position+Vector2.right*(normal.radius*1.8f*Mathf.Min(size.x,size.y)/size.x);
                track.Advance(3,new NoteInput(tip,true),size);
                track.Advance(5,new NoteInput(tip,true),size);
                Require(track.Entries[1].Grade==NoteGrade.Pending,"size setting preserves the cast press requirement");
                track.Advance(5,new NoteInput(tip,true,true),size);
                Require((track.Entries[0].Grade==NoteGrade.Perfect)==(scale>=1) &&
                    (track.Entries[1].Grade==NoteGrade.Perfect)==(scale>=1),
                    "both hit tests track the configured radius across viewports and reloads");
            }
            Require(normal.radius==.034f && cast.radius==.034f && chart.style.radiusScale==2 &&
                !NoteLayout.IsValidSizeScale(float.NaN) && !NoteLayout.IsValidSizeScale(float.PositiveInfinity) &&
                !NoteLayout.IsValidSizeScale(.49f) && !NoteLayout.IsValidSizeScale(1.51f),
                "size settings preserve the authored data and reject invalid scales");
        }

        internal static void CheckPlayLayout(NoteChart chart)
        {
            var track=new NoteTimeline();
            track.LoadChart(chart,"P1");
            var legacy=JsonUtility.FromJson<NoteStyle>("{\"approachScale\":1.55}").Layout;
            var layout=chart.style.Layout;
            Require(layout.RadiusScale==2f && Mathf.Approximately(layout.PositionSpread,1.10f),"play layout doubles size and spreads centres ten percent");
            foreach(var size in new[]{new Vector2(1600,900),new Vector2(800,900)})
            for(int i=0;i<chart.notes.Length;i++) {
                var authored=chart.notes[i];var entry=track.Entries[i];var note=entry.Note;
                Require(note.id==authored.id && note.hitTime==authored.hitTime && entry.ApproachSeconds==authored.ApproachSeconds,"layout preserves musical timing");
                Require(legacy.Center(authored)==authored.Position && legacy.RadiusScale==1,"older chart geometry is unscaled");
                float oldRadius=authored.radius*Mathf.Min(size.x,size.y);
                float radius=note.radius*Mathf.Min(size.x,size.y);
                float outer=MagicNoteGraphic.ApproachRadius(radius,chart.style.approachScale,0);
                Require(Mathf.Abs(radius-2*oldRadius)<.001f && Mathf.Abs(outer-radius-3*.55f*oldRadius)<.001f,"diameter doubles and coloured rim travels three times as far");
                Require(MagicNoteGraphic.ApproachRadius(radius,chart.style.approachScale,1)==radius &&
                    MagicNoteGraphic.GraphicDiameter(radius,chart.style.approachScale)*.5f>outer+5,"ring reaches the judgement rim and fits its graphic");
                Vector2 centre=Vector2.Scale(note.Position,size);
                Require(centre.x>=radius-.001f && centre.x<=size.x-radius+.001f &&
                    centre.y>=size.y*.155f+radius-.001f && centre.y<=size.y-radius+.001f,"complete target stays in the player's field above the action bar");
                float ratio=NoteTimeline.ErrorRatio(note,note.Position+Vector2.right*(radius/size.x),size);
                Require(Mathf.Abs(ratio-1)<.0001f,"visible target rim is the pixel hit boundary");
            }
        }

        public static int CheckChart(NoteChart chart,string name,Action<string> report=null)
        {
            chart.Validate();
            Require(chart.rules.normalHitFromAppearance,"all three songs grade ordinary circles from appearance");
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
                    var a=timeline.Entries[segment].Note;var b=timeline.Entries[segment+1].Note;
                    float progress=(float)((time-a.hitTime)/Math.Max(.000001,b.hitTime-a.hitTime));
                    if(b.hitTime-a.hitTime>.8)progress=(float)((time-b.hitTime+.65)/.65);
                    var point=Vector2.Lerp(a.Position,b.Position,Mathf.Clamp01(progress));
                    bool clicked=false;
                    while(press<notes.Count && notes[press].hitTime<=time) {if(notes[press].kind==NoteKind.Cast)clicked=true;press++;}
                    timeline.Advance(time,new NoteInput(point,true,clicked),size);
                }
                var missed=new List<string>();
                foreach(var entry in timeline.Entries) {
                    if(entry.Grade==NoteGrade.Miss)missed.Add(entry.Note.id);
                    if(entry.Note.kind==NoteKind.Normal && entry.Grade!=NoteGrade.Miss)
                        Require(entry.JudgedAt >= entry.Note.appearTime - .00001 &&
                            entry.JudgedAt <= entry.Note.hitTime + chart.rules.normalWindowSeconds + .00001,
                            "ordinary contact falls between visibility and late deadline");
                }
                Require(missed.Count==0,name+" ideal path misses: "+string.Join(",",missed));
                Require(timeline.JudgedCount==notes.Count,"each target judges once on ideal trajectory");
                var score=scoring.EndRound(true).Snapshot;
                Require(score.Completed && score.Hits==notes.Count && score.TotalScore>0,
                    name+" ideal path scores each note and completes the round");
                Require(sounded.Count == notes.Count, "every successful note gets exactly one cue");
                Require(emitted==casts+climax,"exactly one spell per successful central Cast or climax note");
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
                CheckPlayLayout(chart);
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
