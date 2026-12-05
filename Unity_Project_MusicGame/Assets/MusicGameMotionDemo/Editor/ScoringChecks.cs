using System;
using System.Collections.Generic;
using MusicGame.MotionDemo.Notes;
using RhythmWand.GameplayVFX;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class ScoringChecks
    {
        private static int checks;
        private static void Require(bool value,string message)
        { checks++; if(!value) throw new Exception("SCORING CHECK FAILED: "+message); }
        private static void Reject(Action action,string message)
        { bool rejected=false;try {action();} catch(ArgumentException) {rejected=true;} catch(InvalidOperationException) {rejected=true;} Require(rejected,message); }
        private static NoteDefinition N(int i,NoteKind kind=NoteKind.Normal,string phrase="p",string spell=null) =>
            new NoteDefinition {id="n"+i,phraseId=phrase,hitTime=2+i,appearTime=1+i,kind=kind,spell=spell};
        private static NoteChart Calm(string spell=null) => new NoteChart {notes=new[]{N(0),N(1),N(2,NoteKind.Cast,spell:spell)}};
        private static NoteChart High(int count=1,string spell=null)
        {
            var notes=new NoteDefinition[count];for(int i=0;i<count;i++) notes[i]=N(i,spell:spell);
            return new NoteChart {notes=notes,spellSections=new[]{new SpellSection {startTime=0,phase="climax"}}};
        }
        private static PlayerScoringSession Session(NoteChart chart,string player="P1")
        {var s=new PlayerScoringSession();s.BeginRound("r",player,chart);return s;}
        private static SubmissionStatus Hit(PlayerScoringSession s,NoteDefinition n,NoteGrade grade=NoteGrade.Perfect,string round="r",string player="P1",double? at=null) =>
            s.Submit(round,new NoteJudgement(player,n,grade,at??n.hitTime,0));

        [MenuItem("MusicGame/Checks/New Scoring Rules")]
        public static void Run()
        {
            checks=0;
            CheckExamples();CheckBoundaries();CheckOrdering();CheckValidation();CheckLifecycle();CheckPermutations();
            Debug.Log("SCORING CHECKS PASS: "+checks+" assertions");
        }
        private static void CheckExamples()
        {
            var rows=new[]{
                (NoteGrade.Perfect,NoteGrade.Perfect,(string)null,60m,60m,120m,(BurstDamageTier?)BurstDamageTier.DarkPurple),
                (NoteGrade.Great,NoteGrade.Perfect,(string)null,55m,27.5m,82.5m,(BurstDamageTier?)BurstDamageTier.Magenta),
                (NoteGrade.Good,NoteGrade.Perfect,(string)null,50m,12.5m,62.5m,(BurstDamageTier?)BurstDamageTier.BrightYellow),
                (NoteGrade.Miss,NoteGrade.Perfect,(string)null,40m,0m,40m,(BurstDamageTier?)BurstDamageTier.White),
                (NoteGrade.Perfect,NoteGrade.Miss,(string)null,40m,0m,40m,(BurstDamageTier?)null),
                (NoteGrade.Great,NoteGrade.Perfect,"FireZone",55m,41.25m,96.25m,(BurstDamageTier?)null),
                (NoteGrade.Perfect,NoteGrade.Miss,"FireZone",40m,0m,40m,(BurstDamageTier?)null)};
            foreach(var row in rows)
            {
                var chart=Calm(row.Item3);var s=Session(chart);var spells=new List<SpellResolution>();s.SpellResolved+=spells.Add;
                Hit(s,chart.notes[0]);Hit(s,chart.notes[1],row.Item1);
                Require(spells.Count==0,"normal notes never emit a calm spell");
                Hit(s,chart.notes[2],row.Item2);var snap=s.Snapshot;var result=spells[0];
                Require(spells.Count==1 && snap.RawScore==row.Item4 && snap.BonusScore==row.Item5 && snap.TotalScore==row.Item6,"document calm ledger example");
                Require(result.BeamTier==row.Item7 && result.FinalSubtotal==row.Item6,"document calm spell result");
                Require(result.Success==(row.Item2!=NoteGrade.Miss),"only Cast grade gates group success");
                if(row.Item3=="FireZone") Require(result.QualityRatio==null && result.QualityTheoreticalRaw==null,"fire has no invented beam quality");
                else Require(result.QualityTheoreticalRaw==60,"Cast included in quality denominator");
            }
            foreach(var row in new[]{(NoteGrade.Perfect,40m,35m),(NoteGrade.Great,22.5m,26.25m),(NoteGrade.Good,12.5m,17.5m),(NoteGrade.Miss,0m,0m)})
            foreach(bool fire in new[]{false,true})
            {
                var chart=High(spell:fire?"FireZone":null);var s=Session(chart);Hit(s,chart.notes[0],row.Item1);
                Require(s.Snapshot.TotalScore==(fire?row.Item3:row.Item2),"climax independent single-note score");
            }
            foreach(bool fire in new[]{false,true})
            {
                var chart=High(15,fire?"FireZone":null);var s=Session(chart);
                for(int i=0;i<14;i++) Hit(s,chart.notes[i]);decimal before=s.Snapshot.TotalScore;
                Hit(s,chart.notes[14],NoteGrade.Great);
                Require(s.Snapshot.TotalScore-before==(fire?28.875m:24.75m),"15th hit retains fractional precision");
            }
            Require(PlayerScoringSession.FormatScore(28.875m)=="28.88","display uses away-from-zero rounding");
            var mixed=Calm();mixed.notes=new[]{mixed.notes[0],mixed.notes[1],mixed.notes[2],N(3,phrase:"high"),N(4,phrase:"high",spell:"FireZone")};
            mixed.spellSections=new[]{new SpellSection {startTime=5,phase="climax"}};
            var all=Session(mixed);foreach(var n in mixed.notes) Hit(all,n);
            var final=all.EndRound(true).Snapshot;
            Require(final.TotalScore==195 && final.TheoreticalMaxScore==195 && final.Rank=="φ" && final.Combo==5,"five-note mixed full score is 195");
        }
        private static void CheckBoundaries()
        {
            decimal[] values={0,.001m,69.999m,70,84.999m,85,99.999m,100};
            BurstDamageTier?[] tiers={null,BurstDamageTier.White,BurstDamageTier.White,BurstDamageTier.BrightYellow,BurstDamageTier.BrightYellow,BurstDamageTier.Magenta,BurstDamageTier.Magenta,BurstDamageTier.DarkPurple};
            for(int i=0;i<values.Length;i++) Require(PlayerScoringSession.BeamQuality(values[i],100)==tiers[i],"quality threshold "+values[i]);
            foreach(int c in new[]{9,10,19,20,29,30,39,40,49,50,51,100})
                Require(PlayerScoringSession.ComboMultiplier(c)==1+Math.Min(c/10,5)*.1m,"combo threshold "+c);
            const decimal maximum = 195m;
            Require(PlayerScoringSession.RankFor(0, maximum) == "D", "zero score earns D");
            foreach(var row in new[]{(30m,"C","D"),(45m,"B","C"),(65m,"A","B"),(85m,"S","A"),(100m,"φ","S")})
            {
                decimal threshold = maximum * row.Item1 / 100m;
                Require(PlayerScoringSession.RankFor(threshold, maximum) == row.Item2, "rank at "+row.Item1+"%");
                Require(PlayerScoringSession.RankFor(threshold - .001m, maximum) == row.Item3, "rank just below "+row.Item1+"%");
            }
            Reject(()=>PlayerScoringSession.RankFor(101,100),"overflow score is an error");
            var chart=High(11);chart.notes[9].phraseId=chart.notes[10].phraseId="calm";chart.notes[10].kind=NoteKind.Cast;
            chart.spellSections=new[]{new SpellSection{startTime=0,phase="climax"},new SpellSection{startTime=11,phase="calm"}};
            var s=Session(chart);for(int i=0;i<9;i++)Hit(s,chart.notes[i]);decimal prior=s.Snapshot.TotalScore;
            SpellResolution resolution=null;s.SpellResolved+=r=>resolution=r;
            Hit(s,chart.notes[9]);Hit(s,chart.notes[10]);
            Require(s.Snapshot.TotalScore-prior==88 && s.Snapshot.Combo==11 && resolution.QualityTheoreticalRaw==44,"entry Combo 9 applies 10/11 multipliers to both denominators");
            var missed=Session(chart);for(int i=0;i<9;i++)Hit(missed,chart.notes[i],NoteGrade.Miss);
            missed.SpellResolved+=r=>resolution=r;Hit(missed,chart.notes[9]);Hit(missed,chart.notes[10]);
            Require(resolution.QualityRatio==1 && missed.Snapshot.TheoreticalMaxScore==s.Snapshot.TheoreticalMaxScore,"prior misses do not lower local perfect quality or chart maximum");
        }
        private static void CheckOrdering()
        {
            var chart=Calm();var s=Session(chart);int spells=0;
            s.SpellResolved+=r=>{spells++;Require(s.Snapshot.TotalScore==120,"state committed before spell callback");Require(Hit(s,chart.notes[2])==SubmissionStatus.Duplicate,"reentrant duplicate is harmless");};
            Require(Hit(s,chart.notes[2],at:3.5)==SubmissionStatus.Buffered,"early Cast buffered");
            Require(Hit(s,chart.notes[2])==SubmissionStatus.Duplicate,"buffered result already deduplicated");
            Require(s.Snapshot.TotalScore==0 && s.Snapshot.Combo==0,"buffer does not prematurely advance combo");
            Hit(s,chart.notes[0]);Hit(s,chart.notes[1],at:4.2);
            Require(s.Snapshot.TotalScore==120 && spells==1,"cross-frame ordering matches canonical sequence");
            Require(s.Snapshot.Hits==3 && s.Snapshot.JudgedCount==3,"counts have one source");
            var high=High(2);high.notes[0].id="z";high.notes[1].id="a";high.notes[1].hitTime=high.notes[0].hitTime;
            high.notes[1].appearTime=high.notes[0].appearTime;
            var same=Session(high);Require(Hit(same,high.notes[0])==SubmissionStatus.Buffered,"same-time ordinal ID order");
            Hit(same,high.notes[1],NoteGrade.Miss);Require(same.Snapshot.Combo==1,"same-time Miss precedes later ordinal hit");
            var guard=Session(High(2));var g=High(2);int changed=0;
            guard.ScoreChanged+=_=>{changed++;Require(Hit(guard,g.notes[1])==SubmissionStatus.Rejected,"observer cannot inject an uncommitted note");};
            Hit(guard,g.notes[0]);Require(changed==1 && guard.Snapshot.JudgedCount==1,"reentry has no side effects");
        }
        private static void CheckValidation()
        {
            var chart=Calm();var s=Session(chart);decimal max=s.Snapshot.TheoreticalMaxScore;
            Require(Hit(s,chart.notes[0],NoteGrade.Pending)==SubmissionStatus.Rejected,"Pending rejected");
            Require(Hit(s,chart.notes[0],round:"old")==SubmissionStatus.Rejected,"old round rejected");
            Require(Hit(s,chart.notes[0],player:"P2")==SubmissionStatus.Rejected,"wrong player rejected");
            Require(Hit(s,N(99))==SubmissionStatus.Rejected,"unknown note rejected");
            var wrong=chart.notes[0].Copy();wrong.kind=NoteKind.Cast;
            Require(Hit(s,wrong)==SubmissionStatus.Rejected,"wrong Kind rejected");
            wrong=chart.notes[0].Copy();wrong.hitTime+=.01f;
            Require(Hit(s,wrong)==SubmissionStatus.Rejected,"wrong target time rejected");
            Require(Hit(s,chart.notes[0],at:double.NaN)==SubmissionStatus.Rejected,"invalid event time rejected");
            Require(s.Snapshot.TotalScore==0 && s.Snapshot.JudgedCount==0,"invalid results leave state intact");
            chart.notes[0].hitTime=999;chart.notes[2].spell="FireZone";
            foreach(var n in Calm().notes)Hit(s,n);
            Require(s.Snapshot.TotalScore==120 && s.Snapshot.TheoreticalMaxScore==max,"loaded notes are immutable copies");
            foreach(string spell in new[]{"Protego","Heal"}) Reject(()=>Session(High(spell:spell)),"unsupported spell diagnostic");
            var invalid=Calm();invalid.notes[0].phraseId=null;Reject(()=>Session(invalid),"missing phrase rejected");
            invalid=Calm();invalid.notes[2].kind=NoteKind.Normal;Reject(()=>Session(invalid),"missing Cast rejected");
            invalid=Calm();invalid.notes[0].kind=NoteKind.Cast;Reject(()=>Session(invalid),"multiple Casts rejected");
            invalid=High();invalid.notes[0].action=NoteAction.Attack;Reject(()=>Session(invalid),"legacy action isolated");
            var legacy=Calm();foreach(var n in legacy.notes)n.beamTier="obsolete-value";
            var ignored=Session(legacy);foreach(var n in legacy.notes)Hit(ignored,n);
            Require(ignored.Snapshot.TotalScore==120,"beamTier ignored by new scoring");
            Reject(()=>s.BeginRound("r","P1",Calm()),"new round requires a distinct ID");
        }
        private static void CheckLifecycle()
        {
            var chart=High(4);var p1=Session(chart);var p2=Session(chart,"P2");
            Hit(p1,chart.notes[0]);Hit(p1,chart.notes[1],NoteGrade.Great);Hit(p1,chart.notes[2],NoteGrade.Good);
            Require(p1.Snapshot.Combo==3 && p1.Snapshot.MaxCombo==3,"Great and Good keep Combo");
            Hit(p1,chart.notes[3],NoteGrade.Miss);
            Require(p1.Snapshot.Combo==0 && p1.Snapshot.MaxCombo==3 && p1.Snapshot.Hits==3 && p1.Snapshot.Miss==1,"Miss resets only current Combo");
            Hit(p2,chart.notes[0],player:"P2");Require(p2.Snapshot.Combo==1 && p1.Snapshot.Combo==0,"players are independent");
            var calm=Calm();var partial=Session(calm);Hit(partial,calm.notes[0]);
            Reject(()=>partial.EndRound(true),"incomplete normal finish rejected");
            var end=partial.EndRound(false).Snapshot;
            Require(end.RawScore==20 && end.BonusScore==0 && end.Miss==0 && end.TheoreticalMaxScore==120 && !end.Completed && end.Rank==null,"early ending preserves raw score without fabricated Misses");
            Require(Hit(partial,calm.notes[1])==SubmissionStatus.Rejected,"ended round rejects late input");
            Require(!partial.EndRound(true).Completed,"repeated end cannot upgrade an incomplete round");
            partial.BeginRound("next","P1",calm);Require(Hit(partial,calm.notes[0],round:"next")==SubmissionStatus.Applied,"restart accepts same IDs in new round");
        }

        private static void CheckPermutations()
        {
            var chart=new NoteChart {notes=new[]{N(0),N(1),N(2,NoteKind.Cast),N(3,phrase:"high"),N(4,phrase:"high",spell:"FireZone"),
                N(5,phrase:"last"),N(6,NoteKind.Cast,"last","FireZone")},
                spellSections=new[]{new SpellSection {startTime=5,phase="climax"},new SpellSection {startTime=7,phase="calm"}}};
            var rng=new System.Random(2048);
            for(int run=0;run<100;run++)
            {
                var ordered=Session(chart);var shuffled=Session(chart);var grades=new NoteGrade[chart.notes.Length];
                var order=new int[grades.Length];var spells=new List<string>();var other=new List<string>();
                string Describe(SpellResolution r)=>r.TriggerNoteId+"/"+r.BeamTier+"/"+r.BonusDelta+"/"+r.Success;
                ordered.SpellResolved+=r=>spells.Add(Describe(r));shuffled.SpellResolved+=r=>other.Add(Describe(r));
                for(int i=0;i<grades.Length;i++){grades[i]=(NoteGrade)rng.Next(4);order[i]=i;Hit(ordered,chart.notes[i],grades[i]);}
                for(int i=order.Length-1;i>0;i--){int j=rng.Next(i+1);int swap=order[i];order[i]=order[j];order[j]=swap;}
                foreach(int i in order) Hit(shuffled,chart.notes[i],grades[i]);
                var a=ordered.EndRound(true).Snapshot;var b=shuffled.EndRound(true).Snapshot;
                Require(a.TotalScore==b.TotalScore && a.RawScore==b.RawScore && a.BonusScore==b.BonusScore && a.Combo==b.Combo && a.MaxCombo==b.MaxCombo && a.Rank==b.Rank,"shuffled terminal events equal canonical accounting");
                Require(string.Join(";",spells)==string.Join(";",other),"shuffled events preserve spell order and once-only bonuses");
                Require(a.JudgedCount==a.Perfect+a.Great+a.Good+a.Miss && a.Hits==a.Perfect+a.Great+a.Good,"counter invariants");
            }
            var s=Session(Calm());SpellResolution result=null;s.SpellResolved+=r=>result=r;
            var calm=Calm();Hit(s,calm.notes[2],at:3.5);Hit(s,calm.notes[0]);
            s.Submit("r",new NoteJudgement("P1",calm.notes[1],NoteGrade.Perfect,3,0),4.5);
            Require(result.TargetTime==4 && result.ResolvedAt==4.5,"delayed settlement records observed clock without backdating VFX");
            var stable=Session(calm);Hit(stable,calm.notes[0]);var bad=Calm();bad.notes[1].phraseId="split";
            Reject(()=>stable.BeginRound("invalid","P1",bad),"invalid phrase load rejected transactionally");
            Require(stable.Snapshot.RoundId=="r" && stable.Snapshot.RawScore==20,"failed reload preserves prior state");
            var cross=Calm();cross.spellSections=new[]{new SpellSection {startTime=3,phase="climax"}};
            Reject(()=>Session(cross),"calm phrase cannot cross a phase boundary");
        }
    }
}
