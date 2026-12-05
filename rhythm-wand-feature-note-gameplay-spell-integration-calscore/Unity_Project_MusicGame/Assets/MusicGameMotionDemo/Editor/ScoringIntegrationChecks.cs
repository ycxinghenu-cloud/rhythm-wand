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
                void Hit(int player,int note) => judge.Invoke(game,new object[]{player,new NoteJudgement("P"+(player+1),chart.notes[note],NoteGrade.Perfect,chart.notes[note].hitTime,0)});
                void Require(bool condition,string message){if(!condition)throw new Exception("SCORING HOST CHECK FAILED: "+message);}
                Hit(0,1);Require(sounds==1 && spells==0 && game.GetScore(0)==0,"early Cast gives immediate feedback, deferred score and VFX");
                game.PauseForSceneChange();Hit(0,0);
                Require(game.GetScore(0)==80 && game.GetCombo(0)==2 && spells==1 && sounds==2,"scene pause preserves buffered Cast and group");
                Hit(0,0);Hit(0,1);Require(sounds==2 && spells==1,"duplicates never repeat feedback or VFX");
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
            }
            finally {UnityEngine.Object.DestroyImmediate(obj);}
        }
    }
}
