using System;
using System.Collections.Generic;
using System.Globalization;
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
            CheckTimingSettingsPersistence();
            CheckWebResultDelivery();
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

        [Serializable]
        private sealed class ResultPageData
        {
            public string resultId;
            public string finishedAt;
            public string mode;
            public string title;
            public ResultPageSeat[] players;
        }

        [Serializable]
        private sealed class ResultPageSeat
        {
            public string id;
            public string score;
            public string historicalBest;
            public bool isNewBest;
            public string rank;
            public bool completed;
        }

        private static void CheckWebResultDelivery()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var hostType = typeof(ShrinkingNoteGame);
            var obj = new GameObject("Web settlement delivery check");
            obj.SetActive(false);
            var originalValues = new Dictionary<string, string>();
            try
            {
                var game = obj.AddComponent<ShrinkingNoteGame>();
                var note = new NoteDefinition { id = "normal", appearTime = 1, hitTime = 2 };
                var chart = new NoteChart { title = "网页 & #1 " + Guid.NewGuid().ToString("N"), notes = new[] { note } };
                ResultPageData page = null;
                var ids = new HashSet<string>();
                int deliveries = 0;
                game.ResultsReady += json => { page = JsonUtility.FromJson<ResultPageData>(json); deliveries++; };
                hostType.GetField("integratedPresentation", flags).SetValue(game, true);
                var rounds = new[] { (1, NoteGrade.Perfect), (1, NoteGrade.Perfect),
                    (1, NoteGrade.Great), (2, NoteGrade.Perfect) };
                for (int round = 0; round < rounds.Length; round++)
                {
                    var (count, grade) = rounds[round];
                    hostType.GetField("playerCount", flags).SetValue(game, count);
                    game.LoadChart(chart, new PracticeNoteClock());
                    var keys = new string[count];
                    var previous = new decimal[count];
                    for (int seat = 0; seat < count; seat++)
                    {
                        var key = (string)hostType.GetMethod("ResultHistoryKey", flags).Invoke(game, new object[] { seat });
                        keys[seat] = key;
                        if (!originalValues.ContainsKey(key))
                        {
                            originalValues[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
                            PlayerPrefs.SetString(key, seat == 0 ? "5.75" : "42.25");
                        }
                        previous[seat] = decimal.Parse(PlayerPrefs.GetString(key), CultureInfo.InvariantCulture);
                    }
                    hostType.GetMethod("OnJudged", flags).Invoke(game, new object[] {
                        0, new NoteJudgement("P1", note, grade, note.hitTime, 0) });
                    bool completed = count == 1;
                    var finish = hostType.GetMethod("Finish", flags);
                    finish.Invoke(game, new object[] { "ending", completed });
                    finish.Invoke(game, new object[] { "duplicate", completed });
                    if (deliveries != round + 1 || page?.players?.Length != count || page.title != chart.title ||
                        page.mode != (completed ? "single" : "dual"))
                        throw new Exception("Expected one browser settlement per round with the selected chart and seats.");
                    if (!Guid.TryParse(page.resultId, out _) || !ids.Add(page.resultId) ||
                        !DateTimeOffset.TryParse(page.finishedAt, CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind, out _))
                        throw new Exception("Expected a unique result ID and UTC completion timestamp.");
                    for (int seat = 0; seat < count; seat++)
                    {
                        var row = page.players[seat];
                        var snapshot = game.GetScoreSnapshot(seat);
                        decimal expectedBest = Math.Max(previous[seat], snapshot.TotalScore);
                        if (row.isNewBest != (snapshot.TotalScore > previous[seat]) ||
                            row.historicalBest != PlayerScoringSession.FormatScore(expectedBest) ||
                            decimal.Parse(PlayerPrefs.GetString(keys[seat]), CultureInfo.InvariantCulture) != expectedBest)
                            throw new Exception("Incorrect browser or stored best for " + row.id + " in round " + round);
                        if (row.id != "P" + (seat + 1) || row.completed != completed ||
                            row.rank != (snapshot.Rank ?? "D") ||
                            row.score != PlayerScoringSession.FormatScore(snapshot.TotalScore))
                            throw new Exception("Browser settlement diverged from the scoring snapshot for " + row.id);
                    }
                }
                Debug.Log("WEB SETTLEMENT RECORD PASS: improved, tied and lower scores; independent seats");
            }
            finally
            {
                foreach (var entry in originalValues)
                {
                    if (entry.Value == null) PlayerPrefs.DeleteKey(entry.Key);
                    else PlayerPrefs.SetString(entry.Key, entry.Value);
                }
                PlayerPrefs.Save();
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        private static void CheckTimingSettingsPersistence()
        {
            const string prefix = "RhythmWand.NotePractice.Timing.";
            const string profileKey = prefix + "NormalProfileV1";
            string[] floatKeys = { prefix + "Perfect", prefix + "Great", prefix + "Good", "RhythmWand.NotePractice.SizeScale" };
            string savedProfile = PlayerPrefs.HasKey(profileKey) ? PlayerPrefs.GetString(profileKey) : null;
            float?[] savedFloats = Array.ConvertAll(floatKeys,
                key => PlayerPrefs.HasKey(key) ? (float?)PlayerPrefs.GetFloat(key) : null);
            var obj = new GameObject("Shared note timing preference check");
            obj.SetActive(false);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(ShrinkingNoteGame);
            object Invoke(ShrinkingNoteGame host, string method) => type.GetMethod(method, flags).Invoke(host, null);
            void Set(ShrinkingNoteGame host, string field, object value) => type.GetField(field, flags).SetValue(host, value);
            T Get<T>(ShrinkingNoteGame host, string field) => (T)type.GetField(field, flags).GetValue(host);
            void Require(bool condition, string message)
            {
                if (!condition) throw new Exception("TIMING SETTINGS CHECK FAILED: " + message);
            }
            ShrinkingNoteGame StartHost(NoteChart definition)
            {
                var host = obj.AddComponent<ShrinkingNoteGame>();
                Invoke(host, "LoadJudgementPreferences");
                host.LoadChart(definition, new PracticeNoteClock());
                Set(host, "mousePreview", true);
                return host;
            }
            try
            {
                PlayerPrefs.DeleteKey(profileKey);
                var legacy = new Vector3(.20f, .40f, .65f);
                PlayerPrefs.SetFloat(floatKeys[0], legacy.x);
                PlayerPrefs.SetFloat(floatKeys[1], legacy.y);
                PlayerPrefs.SetFloat(floatKeys[2], legacy.z);
                PlayerPrefs.SetFloat(floatKeys[3], 1f);
                var definition = new NoteChart {
                    rules = new NoteRules { normalHitFromAppearance = true, normalPerfectSeconds = .15f,
                        normalGreatSeconds = .25f, normalWindowSeconds = .45f },
                    notes = new[] { new NoteDefinition { id = "ordinary", appearTime = 1, hitTime = 2 },
                        new NoteDefinition { id = "button", appearTime = 3, hitTime = 4, kind = NoteKind.Cast } }
                };
                var game = StartHost(definition);
                Require(game.JudgementWindows == legacy && game.EarlyJudgementWindows == new Vector2(legacy.x, legacy.y)
                    && !game.AllEarlyPerfect, "existing player preferences initially use the old symmetric grading");
                var early = new Vector2(.25f, .65f);
                var late = new Vector3(0f, .80f, 2.5f);
                Invoke(game, "OpenTimingSettings");
                Set(game, "draftAllEarlyPerfect", true);
                Set(game, "draftEarlyWindows", early);
                Set(game, "draftWindows", late);
                Set(game, "draftSizeScale", 1.25f);
                Set(game, "draftUseChartDefaults", false);
                Invoke(game, "CloseTimingSettings");
                Require(!Get<bool>(game, "timingSettingsOpen") && PlayerPrefs.HasKey(profileKey),
                    "closing the panel saves the shared timing profile");
                Require(Get<NoteChart>(game, "chart").rules.normalWindowSeconds == legacy.z,
                    "saving leaves the current round's timing alone");
                Invoke(game, "OpenTimingSettings");
                Require(Get<bool>(game, "draftAllEarlyPerfect") && Get<Vector3>(game, "draftWindows") == late
                    && Get<float>(game, "draftSizeScale") == 1.25f, "reopening shows the saved edits");
                Invoke(game, "CloseTimingSettings");
                Invoke(game, "BeginRound");
                var applied = Get<NoteChart>(game, "chart").rules;
                Require(applied.normalAllEarlyPerfect && applied.normalPerfectSeconds == 0f
                    && applied.normalWindowSeconds == 2.5f, "starting the next round applies the edited settings");
                var tracks = Get<NoteTimeline[]>(game, "timelines");
                var viewport = new Vector2(1600, 900);
                var button = tracks[0].Entries[1];
                tracks[0].Advance(button.Note.appearTime+.01, new NoteInput(button.Note.Position, true), viewport);
                Require(button.Grade == NoteGrade.Pending, "being inside a pink note alone does not judge it");
                tracks[0].Advance(5.25, new NoteInput(button.Note.Position, true, true), viewport);
                Require(button.LateWindowSeconds == late.z && button.Grade == NoteGrade.Good && button.JudgedAt == 5.25,
                    "Cast uses the saved late window and the actual press time, even with legacy settings present");
                var otherButton = tracks[1].Entries[1];
                tracks[1].Advance(otherButton.Note.appearTime+.01, new NoteInput(otherButton.Note.Position, true, true), viewport);
                Require(otherButton.Grade == NoteGrade.Perfect,
                    "a visible Cast hit early on P2 uses the same all-early-Perfect profile");
                var restarted = StartHost(definition);
                Require(restarted.AllEarlyPerfect && restarted.JudgementWindows == late && restarted.NoteSizeScale == 1.25f,
                    "a fresh instance reads the saved timing and size");
                Invoke(restarted, "OpenTimingSettings");
                Set(restarted, "draftAllEarlyPerfect", false);
                Set(restarted, "draftEarlyWindows", early);
                Invoke(restarted, "CloseTimingSettings");
                Require(!restarted.AllEarlyPerfect && restarted.EarlyJudgementWindows == early && restarted.JudgementWindows == late,
                    "manual early thresholds are independent of the late thresholds");
                var authored = new Vector3(.15f, .25f, .45f);
                Invoke(restarted, "OpenTimingSettings");
                Set(restarted, "draftUseChartDefaults", true);
                Set(restarted, "draftAllEarlyPerfect", false);
                Set(restarted, "draftEarlyWindows", new Vector2(authored.x, authored.y));
                Set(restarted, "draftWindows", authored);
                Set(restarted, "draftSizeScale", 1f);
                Invoke(restarted, "CloseTimingSettings");
                Invoke(restarted, "BeginRound");
                Require(!restarted.AllEarlyPerfect && restarted.JudgementWindows == authored && restarted.NoteSizeScale == 1f,
                    "restore returns to the song defaults even after a round with overrides");
                definition.rules.normalPerfectSeconds = .10f;
                definition.rules.normalGreatSeconds = .30f;
                definition.rules.normalWindowSeconds = .55f;
                restarted.LoadChart(definition, new PracticeNoteClock());
                Require(restarted.JudgementWindows == new Vector3(.10f, .30f, .55f),
                    "restored settings follow the defaults of the next loaded chart");
                Debug.Log("TIMING SETTINGS PERSISTENCE PASS: close, reopen, restart, old preferences, Cast and chart defaults");
            }
            finally
            {
                if (savedProfile == null) PlayerPrefs.DeleteKey(profileKey);
                else PlayerPrefs.SetString(profileKey, savedProfile);
                for (int i = 0; i < floatKeys.Length; i++)
                {
                    if (savedFloats[i].HasValue) PlayerPrefs.SetFloat(floatKeys[i], savedFloats[i].Value);
                    else PlayerPrefs.DeleteKey(floatKeys[i]);
                }
                PlayerPrefs.Save();
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }
}
