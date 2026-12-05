using System;
using System.Globalization;
using PveEnvironment;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private readonly decimal[] resultHistoricalBest = new decimal[2];
        private readonly bool[] resultIsNewBest = new bool[2];
        private readonly bool[] resultHistoryPrepared = new bool[2];
        private bool webResultPublished;

        private void ResetResultHistory()
        {
            for (int p = 0; p < 2; p++)
            {
                resultHistoricalBest[p] = 0;
                resultIsNewBest[p] = false;
                resultHistoryPrepared[p] = false;
            }
            webResultPublished = false;
        }

        private void RecordResultHistory(int player, decimal score)
        {
            if (player < 0 || player >= resultHistoryPrepared.Length || resultHistoryPrepared[player]) return;

            decimal previous = ReadHistoricalBest(ResultHistoryKey(player));
            resultHistoricalBest[player] = previous;
            resultIsNewBest[player] = score > previous;
            if (score > previous)
                PlayerPrefs.SetString(ResultHistoryKey(player), score.ToString(CultureInfo.InvariantCulture));
            resultHistoryPrepared[player] = true;
            PlayerPrefs.Save();
        }

        private decimal ReadHistoricalBest(string key)
        {
            string saved = PlayerPrefs.GetString(key, "");
            return decimal.TryParse(saved, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value) && value >= 0
                ? value : 0;
        }

        private string ResultHistoryKey(int player)
        {
            string song = PveBattleSession.Instance?.SongId;
            if (string.IsNullOrWhiteSpace(song)) song = chart?.title;
            if (string.IsNullOrWhiteSpace(song)) song = "unknown-song";
            string mode = PveBattleSession.Instance?.Mode;
            if (string.IsNullOrWhiteSpace(mode)) mode = playerCount == 1 ? "single" : "dual";
            return "RhythmWand.ResultBest." + mode + "." + song + ".P" + (player + 1);
        }

        [Serializable]
        private sealed class WebResultPayload
        {
            public string songId;
            public string title;
            public string mode;
            public WebResultPlayer[] players;
        }

        [Serializable]
        private sealed class WebResultPlayer
        {
            public string id;
            public string score;
            public string totalScore;
            public string historicalBest;
            public bool isNewBest;
            public string rank;
            public string completion;
            public int maxCombo;
            public int perfect;
            public int great;
            public int good;
            public int miss;
            public bool completed;
        }

        private void PublishResultToWeb()
        {
            if (webResultPublished || !integratedPresentation) return;

            int count = Mathf.Max(1, playerCount);
            string songId = chart?.musicResource switch
            {
                "NoteMusic/hedwig-theme" => NoteSongCatalog.Hedwig,
                "NoteMusic/harry-wondrous-world" => NoteSongCatalog.Harry,
                "NoteMusic/christmas-at-hogwarts" => NoteSongCatalog.Christmas,
                _ => chart?.title ?? "Unknown song"
            };
            var payload = new WebResultPayload
            {
                songId = songId,
                title = songId,
                mode = PveBattleSession.Instance?.Mode ?? (count == 1 ? "single" : "dual"),
                players = new WebResultPlayer[count]
            };
            for (int p = 0; p < count; p++)
            {
                PlayerScoreSnapshot snapshot = scores[p].Snapshot;
                payload.players[p] = new WebResultPlayer
                {
                    id = "P" + (p + 1),
                    score = PlayerScoringSession.FormatScore(snapshot.TotalScore),
                    totalScore = snapshot.TheoreticalMaxScore.ToString(CultureInfo.InvariantCulture),
                    historicalBest = ResultScore(resultHistoricalBest[p]),
                    isNewBest = resultIsNewBest[p],
                    rank = snapshot.TheoreticalMaxScore > 0
                        ? PlayerScoringSession.RankFor(snapshot.TotalScore, snapshot.TheoreticalMaxScore) : "D",
                    completion = ResultPercent(snapshot.ScoreRatio),
                    maxCombo = snapshot.MaxCombo,
                    perfect = snapshot.Perfect,
                    great = snapshot.Great,
                    good = snapshot.Good,
                    miss = snapshot.Miss,
                    completed = snapshot.Completed
                };
            }

            string json = JsonUtility.ToJson(payload);
            string url = MusicGame.MotionDemo.PveNotesIntegration.PairPageUrl + "?result=" + Uri.EscapeDataString(json);
            webResultPublished = true;
            Application.OpenURL(url);
            if (!Application.isEditor) PveBattleSession.Instance?.ReturnToMenu();
        }

        private static string ResultScore(decimal score)
        {
            return score <= 0 ? "0" : PlayerScoringSession.FormatScore(score);
        }

        private static string ResultPercent(decimal ratio)
        {
            if (ratio <= 0) return "0.00%";
            return (ratio * 100m).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }
    }
}
