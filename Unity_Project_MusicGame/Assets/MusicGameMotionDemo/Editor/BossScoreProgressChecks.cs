#if UNITY_EDITOR
using System;
using System.IO;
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
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

        [MenuItem("MusicGame/Checks/Boss Score Milestone")]
        public static void Run()
        {
            CheckDecimalBoundary();
            CheckAuthoredCharts();
            CheckRound();
            Debug.Log("BOSS SCORE CHECKS PASS: decimal threshold, three charts, actual scoring, per-player forms and round reset");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("BOSS SCORE CHECK FAILED: " + message);
        }

        private static void CheckDecimalBoundary()
        {
            var milestone = new NoteBossProgress();
            milestone.Reset(.3f);
            milestone.Observe(default);
            milestone.Observe(new NoteScoreTotals(300.029m, 1000.1m));
            Require(!milestone.IsReached, "display rounding cannot cross the threshold");
            milestone.Observe(new NoteScoreTotals(300.03m, 1000.1m));
            Require(milestone.IsReached, "exact fractional threshold is inclusive");
            milestone.Reset(0f);
            milestone.Observe(new NoteScoreTotals(100, 100));
            Require(!milestone.IsReached, "zero disables the milestone");
        }

        private static void CheckAuthoredCharts()
        {
            foreach (string song in new[] { NoteSongCatalog.Hedwig, NoteSongCatalog.Harry, NoteSongCatalog.Christmas })
            {
                string path = Path.Combine(Application.streamingAssetsPath, "Notes", NoteSongCatalog.ChartFile(song));
                var chart = JsonUtility.FromJson<NoteChart>(File.ReadAllText(path));
                Require(chart.boss?.damagedScoreRatio == .3f, song + " must configure 30 percent");
                var scoring = new PlayerScoringSession();
                scoring.BeginGameplayRound("boss-check", "P1", chart);
                decimal maximum = scoring.Snapshot.TheoreticalMaxScore;
                Require(maximum > 0, song + " full-song maximum must be positive");
                Debug.Log($"BOSS SCORE CHART: {song} | maximum={maximum} | threshold={maximum * (decimal)chart.boss.damagedScoreRatio}");
            }
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, Fields).SetValue(target, value);

        private static void Call(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, Fields).Invoke(target, args);

        private static PveBossFormController[] CreateForms(GameObject root, PveBattleVfxController combat)
        {
            var rigs = (Array)typeof(PveBattleVfxController).GetField("players", Fields).GetValue(combat);
            var forms = new PveBossFormController[2];
            for (int p = 0; p < forms.Length; p++)
            {
                var boss = new GameObject("Boss P" + (p + 1));
                boss.transform.SetParent(root.transform, false);
                forms[p] = boss.AddComponent<PveBossFormController>();
                forms[p].Configure(new Sprite[1], new Sprite[1], "Test");
                object rig = Activator.CreateInstance(rigs.GetType().GetElementType(), true);
                SetField(rig, "Form", forms[p]);
                rigs.SetValue(rig, p);
            }
            return forms;
        }

        private static void CheckRound()
        {
            var root = new GameObject("Isolated Boss score checks");
            root.SetActive(false);
            try
            {
                var game = root.AddComponent<ShrinkingNoteGame>();
                var integration = root.AddComponent<PveNotesIntegration>();
                var battle = root.AddComponent<PveBattleSession>();
                var combat = root.AddComponent<PveBattleVfxController>();
                SetField(battle, "<CombatVfx>k__BackingField", combat);
                SetField(integration, "game", game);
                SetField(integration, "battle", battle);
                SetField(integration, "bound", true);
                var forms = CreateForms(root, combat);
                game.RoundReset += () => Call(integration, "ResetBossProgress");
                var chart = new NoteChart {
                    boss = new NoteBossRules { damagedScoreRatio = .3f },
                    spellSections = new[] { new SpellSection { startTime = 0, phase = "climax" } },
                    notes = new NoteDefinition[5]
                };
                for (int i = 0; i < chart.notes.Length; i++)
                    chart.notes[i] = new NoteDefinition { id = "n" + i, appearTime = i + 1, hitTime = i + 2, spell = "FireZone" };
                game.LoadChart(chart, new PracticeNoteClock());
                SetField(battle, "<Mode>k__BackingField", "single");
                void Refresh() => Call(integration, "UpdateBossProgress");
                void Hit(int player, int index, NoteGrade grade)
                {
                    var note = chart.notes[index];
                    Call(game, "OnJudged", player, new NoteJudgement("P" + (player + 1), note, grade, note.hitTime, 0));
                }
                Hit(0, 0, NoteGrade.Perfect);
                Hit(1, 0, NoteGrade.Perfect);
                Hit(1, 1, NoteGrade.Perfect);
                Hit(1, 2, NoteGrade.Great);
                Refresh();
                Require(game.GetScore(0) == 35m && !forms[0].IsDamaged && !forms[1].IsDamaged,
                    "below-threshold P1 and inactive P2 retain normal forms");
                SetField(battle, "<Mode>k__BackingField", "dual");
                Refresh();
                Require(!forms[0].IsDamaged && forms[1].IsDamaged, "above-threshold P2 changes independently");
                Hit(0, 1, NoteGrade.Good);
                Refresh();
                var atBoundary = game.GetScoreSnapshot(0);
                Require(atBoundary.RawScore == 30m && atBoundary.BonusScore == 22.5m &&
                        atBoundary.TotalScore == 52.5m && atBoundary.TheoreticalMaxScore == 175m && forms[0].IsDamaged,
                    "30 percent uses exact gameplay points including spell bonuses and the full-song maximum");
                var animator = forms[0].GetComponent<PveBossFrameAnimator>();
                SetField(animator, "startTime", -100f);
                Refresh();
                Require((float)typeof(PveBossFrameAnimator).GetField("startTime", Fields).GetValue(animator) == -100f,
                    "refreshing an already damaged Boss preserves its animation");
                // A freshly bound scene supplies a normal form while the round keeps its progress.
                forms[0].SetNormalForm();
                Refresh();
                Require(forms[0].IsDamaged, "a replacement normal form picks up the active milestone");
                SetField(game, "mousePreview", true);
                Call(game, "BeginRound");
                Refresh();
                Require(game.GetScore(0) == 0 && game.GetScore(1) == 0 && !forms[0].IsDamaged && !forms[1].IsDamaged,
                    "a replay clears both player milestones and forms");
                chart.boss = null;
                game.LoadChart(chart, new PracticeNoteClock());
                for (int i = 0; i < chart.notes.Length; i++) Hit(0, i, NoteGrade.Perfect);
                Refresh();
                Require(game.GetScore(0) == 175m && !forms[0].IsDamaged, "charts without a policy keep the normal Boss");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
#endif
