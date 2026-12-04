using System;
using System.Reflection;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class ScoringIntegrationChecks
    {
        [MenuItem("MusicGame/Checks/Scoring Integration Regression")]
        public static void Run()
        {
            BrowserControlChecks.Run(false);
            ShrinkingNoteChecks.Run(false);
            CheckHostLifecycle();
            PveNotesChecks.Run();
            CalibratedScreenAimChecks.Run();
            NaturalWandChecks.Run();
            Debug.Log("SCORING INTEGRATION REGRESSION PASS");
        }

        public static void CheckHostLifecycle()
        {
            var obj=new GameObject("Scoring host lifecycle check");obj.SetActive(false);
            try
            {
                var game=obj.AddComponent<ShrinkingNoteGame>();
                var chart=new NoteChart {notes=new[]{
                    new NoteDefinition {id="normal",phraseId="p",appearTime=1,hitTime=2},
                    new NoteDefinition {id="cast",phraseId="p",appearTime=2,hitTime=3,kind=NoteKind.Cast}}};
                var clock=new PracticeNoteClock();game.LoadChart(chart,clock);
                const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
                var type=typeof(ShrinkingNoteGame);var judge=type.GetMethod("OnJudged",flags);
                int sounds=0,spells=0;game.NoteHitSoundRequested+=_=>sounds++;game.SpellResolved+=r=>{if(r.Success)spells++;};
                void HitNote(int player,NoteDefinition note) => judge.Invoke(game,new object[]{player,new NoteJudgement("P"+(player+1),note,NoteGrade.Perfect,note.hitTime,0)});
                void Hit(int player,int note) => HitNote(player,chart.notes[note]);
                void Require(bool condition,string message){if(!condition)throw new Exception("SCORING HOST CHECK FAILED: "+message);}
                Hit(0,1);Require(sounds==1 && spells==0 && game.GetScore(0)==0,"early Cast gives immediate hit feedback with score and bonus pending");
                game.PauseForSceneChange();Hit(0,0);
                Require(game.GetScore(0)==80 && game.GetCombo(0)==2 && spells==1 && sounds==2,"scene pause preserves buffered Cast and group");
                Hit(0,0);Hit(0,1);Require(sounds==2 && spells==1,"duplicates never repeat hit feedback or spell settlement");
                Require(game.GetScore(1)==0 && game.GetCombo(1)==0,"host keeps P2 separate");
                type.GetMethod("Finish",flags).Invoke(game,new object[]{"test",true});
                Require(game.GetScoreSnapshot(0).Completed && game.GetScoreSnapshot(0).Rank=="φ","normal finish exposes full result");
                string previous=game.GetScoreSnapshot(0).RoundId;
                type.GetField("mousePreview",flags).SetValue(game,true);
                type.GetMethod("BeginRound",flags).Invoke(game,null);
                Require(game.GetScore(0)==0 && game.GetScoreSnapshot(0).RoundId!=previous,"restart creates new round identity");
                Hit(0,0);game.PauseForSceneChange();Require(game.GetCombo(0)==1 && game.GetScore(0)==20,"pause preserves raw score and Combo");
                type.GetMethod("Finish",flags).Invoke(game,new object[]{"early",false});
                Require(!game.GetScoreSnapshot(0).Completed && game.GetScore(0)==20 && game.GetScoreSnapshot(0).Miss==0,"early exit preserves earned points without fake misses");

                type.GetMethod("BeginRound",flags).Invoke(game,null);
                Hit(0,0);Hit(0,1);
                int settledSpells=spells,settledSounds=sounds;
                game.ScheduleNote(new NoteDefinition {id="tail",phraseId="tail",kind=NoteKind.Cast,appearTime=4,hitTime=5});
                Require(game.GetScore(0)==80 && spells==settledSpells && sounds==settledSounds,"extending a chart never replays a settled spell or its hit feedback");

                var first=new NoteDefinition {id="free-1",appearTime=1,hitTime=2};
                var second=new NoteDefinition {id="free-2",appearTime=3,hitTime=4};
                game.LoadChart(new NoteChart {notes=new[]{first}},new PracticeNoteClock());
                type.GetMethod("BeginRound",flags).Invoke(game,null);
                string freeRound=game.GetScoreSnapshot(0).RoundId;
                HitNote(0,first);
                Require(game.GetScore(0)==20 && game.GetCombo(0)==1,"ordinary practice note without a phrase earns its base score");
                int firstSounds=sounds,firstSpells=spells;
                game.ScheduleNote(second);
                HitNote(0,first);
                Require(game.GetScoreSnapshot(0).RoundId==freeRound && game.GetScoreSnapshot(0).TotalNotes==2 &&
                    game.GetScore(0)==20 && game.GetCombo(0)==1 && sounds==firstSounds && spells==firstSpells,
                    "scheduling and resubmitting a judged note preserve the round, score, combo and feedback");
                HitNote(0,second);
                Require(game.GetScore(0)==40 && game.GetCombo(0)==2 && sounds==firstSounds+1 && spells==firstSpells,
                    "new ordinary practice note scores exactly once without a spell");
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
