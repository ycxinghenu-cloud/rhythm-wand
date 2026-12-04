#if UNITY_EDITOR
using System;
using System.Reflection;
using MusicGame.MotionDemo.Notes;
using PveEnvironment;
using PveEnvironment.CombatVFX;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class BossScoreProgressChecks
    {
        private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
        private static int checks;
        private static void Require(bool condition,string message)
        {checks++;if(!condition)throw new Exception("BOSS SCORE CHECK FAILED: "+message);}
        private static void Set(object target,string field,object value) => target.GetType().GetField(field,Fields).SetValue(target,value);
        private static void Call(object target,string method) => target.GetType().GetMethod(method,Fields).Invoke(target,null);

        [MenuItem("MusicGame/Checks/Boss Score Milestone")]
        public static void Run()
        {
            checks=0;
            var progress=new NoteBossProgress();progress.Reset(.7f);
            progress.Observe(new NoteScoreTotals(699.999m,1000));
            Require(!progress.IsReached,"below 70 percent must not round up");
            progress.Observe(default);progress.Observe(new NoteScoreTotals(-1,1000));
            Require(!progress.IsReached,"unavailable/invalid scores cannot trigger");
            progress.Observe(new NoteScoreTotals(700,1000));Require(progress.IsReached,"exact threshold is inclusive");
            progress.Observe(default);Require(progress.IsReached,"milestone stays latched");
            progress.Reset(.7f);progress.Observe(new NoteScoreTotals(700.05m,1000.1m));
            Require(!progress.IsReached,"fractional full-song maximum remains precise");
            progress.Observe(new NoteScoreTotals(700.07m,1000.1m));Require(progress.IsReached,"fractional exact threshold");
            progress.Reset(0);progress.Observe(new NoteScoreTotals(1000,1000));Require(!progress.IsReached,"zero disables milestone");

            var root=new GameObject("Isolated Boss score checks");root.SetActive(false);
            try {
                var game=root.AddComponent<ShrinkingNoteGame>();
                var integration=root.AddComponent<PveNotesIntegration>();
                var battle=root.AddComponent<PveBattleSession>();
                var combat=root.AddComponent<PveBattleVfxController>();
                Set(battle,"<CombatVfx>k__BackingField",combat);
                Set(integration,"game",game);Set(integration,"battle",battle);Set(integration,"bound",true);
                var players=(Array)typeof(PveBattleVfxController).GetField("players",Fields).GetValue(combat);
                var rigType=players.GetType().GetElementType();
                var forms=new PveBossFormController[2];
                for(int p=0;p<2;p++) {
                    var boss=new GameObject("Boss P"+(p+1));boss.SetActive(false);boss.transform.SetParent(root.transform);
                    forms[p]=boss.AddComponent<PveBossFormController>();
                    forms[p].Configure(new Sprite[1],new Sprite[1],"Test");
                    var rig=Activator.CreateInstance(rigType,true);Set(rig,"Form",forms[p]);players.SetValue(rig,p);
                }
                var chart=new NoteChart {boss=new NoteBossRules{damagedScoreRatio=.7f},notes=new NoteDefinition[10]};
                for(int i=0;i<10;i++)chart.notes[i]=new NoteDefinition{id="n"+i,appearTime=i+1,hitTime=i+2};
                int resets=0;
                game.RoundReset+=()=>{resets++;Call(integration,"ResetBossProgress");};
                game.LoadChart(chart);
                Require(resets==1 && game.GetScoreTotals(0).TheoreticalMaxScore==3000,"load resets milestone and supplies legacy full-song max");
                chart.boss.damagedScoreRatio=.2f;
                Require(game.BossDamagedScoreRatio==.7f,"threshold is part of the round snapshot");
                var scores=(NoteScore[])typeof(ShrinkingNoteGame).GetField("scores",Fields).GetValue(game);
                for(int i=0;i<7;i++)scores[0].Add(new NoteJudgement("P1",chart.notes[i],NoteGrade.Perfect,i+2,0));
                Call(integration,"UpdateBossProgress");
                Require(forms[0].IsDamaged && !forms[1].IsDamaged,"real legacy score triggers P1 alone at 70 percent");
                var animator=forms[0].GetComponent<PveBossFrameAnimator>();Set(animator,"startTime",-123f);
                Call(integration,"UpdateBossProgress");
                Require((float)typeof(PveBossFrameAnimator).GetField("startTime",Fields).GetValue(animator)==-123f,
                    "repeated updates do not restart the damaged animation");
                Set(game,"mousePreview",true);Call(game,"BeginRound");
                Require(resets==2 && !forms[0].IsDamaged && !forms[1].IsDamaged,"restart restores both normal forms");
                Require(game.GetScoreTotals(0).TotalScore==0,"restart clears legacy points");

                var totals=new[]{new NoteScoreTotals(699.99m,1000),new NoteScoreTotals(700,1000)};
                game.SetScoreTotalsProvider(p=>totals[p]);
                Set(battle,"<Mode>k__BackingField","single");Call(integration,"UpdateBossProgress");
                Require(!forms[0].IsDamaged && !forms[1].IsDamaged,"single player does not evaluate the inactive P2 score");
                Set(battle,"<Mode>k__BackingField","dual");
                Call(integration,"UpdateBossProgress");
                Require(!forms[0].IsDamaged && forms[1].IsDamaged,"external scoring provider uses its own score/max and isolates P2");
                totals[0]=new NoteScoreTotals(700,1000);Call(integration,"UpdateBossProgress");
                Require(forms[0].IsDamaged,"external provider crossing threshold applies");
                var session=typeof(ShrinkingNoteGame).GetNestedType("Session",BindingFlags.NonPublic);
                Set(game,"state",Enum.Parse(session,"Playing"));
                game.SetPaused(true);Call(integration,"UpdateBossProgress");
                Require(typeof(ShrinkingNoteGame).GetField("state",Fields).GetValue(game).ToString()=="Paused" &&
                    resets==2 && forms[0].IsDamaged,"pause does not reset milestone");
                // A newly loaded scene owns new normal Boss forms. Replacing the
                // visual state does not discard the same round's latched progress.
                forms[0].SetNormalForm();totals[0]=default;Call(integration,"UpdateBossProgress");
                Require(forms[0].IsDamaged,"scene rebind reapplies latched form even while score provider is unavailable");
                chart.boss=null;game.LoadChart(chart);totals[0]=new NoteScoreTotals(1000,1000);
                Call(integration,"UpdateBossProgress");
                Require(!forms[0].IsDamaged && !forms[1].IsDamaged,"omitted policy preserves legacy charts without auto switching");
                game.SetScoreTotalsProvider(null);Require(game.GetScoreTotals(0).TotalScore==0,"null returns to paired legacy score/max");
                foreach(float invalid in new[]{-.1f,1.01f,float.NaN,float.PositiveInfinity}) {
                    chart.boss=new NoteBossRules{damagedScoreRatio=invalid};bool rejected=false;
                    try{chart.Validate();}catch(ArgumentException){rejected=true;}
                    Require(rejected,"invalid Boss threshold rejected");
                }
                chart.boss=new NoteBossRules{damagedScoreRatio=.7f};
                Require(JsonUtility.FromJson<NoteChart>(JsonUtility.ToJson(chart)).boss.damagedScoreRatio==.7f,
                    "editor save/load retains policy");
            }
            finally {UnityEngine.Object.DestroyImmediate(root);}
            Debug.Log("BOSS SCORE CHECKS PASS: "+checks+" assertions");
        }
    }
}
#endif
