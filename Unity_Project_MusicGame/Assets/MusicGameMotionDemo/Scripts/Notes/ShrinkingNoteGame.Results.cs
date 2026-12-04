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

        private void ResetResultHistory()
        {
            for (int p = 0; p < 2; p++)
            {
                resultHistoricalBest[p] = 0;
                resultIsNewBest[p] = false;
                resultHistoryPrepared[p] = false;
            }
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

        private void DrawIntegratedResultGui()
        {
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            bool oldEnabled = GUI.enabled;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Screen.width / 1600f, Screen.height / 900f, 1));
            GUI.enabled = true;

            Color gold = new Color(.95f, .82f, .53f);
            Color soft = new Color(.82f, .77f, .88f);
            Color violet = new Color(.56f, .39f, .75f);

            Fill(new Rect(0, 0, 1600, 900), new Color(.025f, .016f, .065f, .97f));
            Fill(new Rect(0, 0, 1600, 900), new Color(.16f, .06f, .24f, .16f));
            DrawFrame(new Rect(52, 34, 1496, 816), new Color(.82f, .64f, .36f, .55f), new Color(.07f, .035f, .12f, .70f));

            GUI.Label(new Rect(80, 58, 520, 26), "THE SPELL IS COMPLETE", TextStyle(13, soft, false, true));
            GUI.Label(new Rect(80, 83, 850, 48), "本局结算", TextStyle(38, gold));
            GUI.Label(new Rect(930, 76, 505, 38), chart == null ? "律动魔杖" : chart.title,
                TextStyle(22, soft, false, false));
            Fill(new Rect(80, 135, 1440, 1), new Color(.82f, .64f, .36f, .35f));
            GUI.Label(new Rect(760, 120, 80, 34), "✧", TextStyle(25, gold, true, true));

            int cards = Mathf.Max(1, playerCount);
            float margin = cards == 1 ? 150f : 78f;
            float gap = cards == 1 ? 0f : 22f;
            float cardWidth = (1600f - margin * 2f - gap * (cards - 1)) / cards;
            for (int p = 0; p < cards; p++)
                DrawResultPlayerCard(p, new Rect(margin + p * (cardWidth + gap), 160, cardWidth, 540), gold, soft, violet);

            GUI.Label(new Rect(80, 724, 1440, 24), "结算记录已保存 · 你的下一段旋律正在等待", TextStyle(15, soft, true));
            GUIStyle button = ResultButtonStyle(22, gold);
            if (DrawResultButton(new Rect(350, 766, 360, 58), "返回选曲", button))
                ReturnRequested?.Invoke();
            if (DrawResultButton(new Rect(890, 766, 360, 58), "返回主菜单", button))
                MainMenuRequested?.Invoke();
            GUI.Label(new Rect(80, 838, 1440, 22), "RETURN TO SONG SELECT                         RETURN TO MAIN MENU",
                TextStyle(10, new Color(.64f, .57f, .73f), true, true));

            GUI.color = oldColor;
            GUI.matrix = oldMatrix;
            GUI.enabled = oldEnabled;
        }

        private void DrawResultPlayerCard(int player, Rect rect, Color gold, Color soft, Color violet)
        {
            PlayerScoreSnapshot snapshot = scores[player].Snapshot;
            DrawFrame(rect, new Color(.76f, .59f, .34f, .62f), new Color(.10f, .055f, .16f, .92f));
            Fill(new Rect(rect.x + 12, rect.y + 12, rect.width - 24, 1), new Color(.84f, .69f, .42f, .25f));

            string playerLabel = playerCount == 1 ? "SOLO SPELL" : "PLAYER " + (player + 1);
            GUI.Label(new Rect(rect.x + 26, rect.y + 22, 260, 24), playerLabel, TextStyle(12, soft, false, true));
            GUI.Label(new Rect(rect.x + 26, rect.y + 48, 280, 24), "本局分数", TextStyle(16, soft));
            GUI.Label(new Rect(rect.x + 26, rect.y + 72, rect.width - 245, 64), ResultScore(snapshot.TotalScore),
                TextStyle(rect.width < 900 ? 43 : 55, gold, false, true));

            GUI.Label(new Rect(rect.x + 28, rect.y + 145, 230, 22), "历史最高分", TextStyle(13, soft));
            GUI.Label(new Rect(rect.x + 28, rect.y + 168, 300, 36), ResultScore(resultHistoricalBest[player]),
                TextStyle(25, resultIsNewBest[player] ? gold : soft, false, true));
            if (resultIsNewBest[player])
                GUI.Label(new Rect(rect.x + 330, rect.y + 174, rect.width - 550, 24), "✦ NEW RECORD", TextStyle(12, gold, false, true));

            Rect rank = new Rect(rect.x + rect.width - 190, rect.y + 30, 154, 164);
            DrawFrame(rank, new Color(violet.r, violet.g, violet.b, .75f), new Color(.20f, .10f, .29f, .72f));
            GUI.Label(new Rect(rank.x, rank.y + 16, rank.width, 22), "RANK · 评级", TextStyle(11, soft, true, true));
            string rankValue = string.IsNullOrEmpty(snapshot.Rank) ? "D" : snapshot.Rank;
            GUI.Label(new Rect(rank.x, rank.y + 42, rank.width, 88), rankValue, TextStyle(62, gold, true, true));

            Fill(new Rect(rect.x + 26, rect.y + 224, rect.width - 52, 1), new Color(.76f, .59f, .34f, .38f));
            string[] labels = { "最大连击 Combo", "Perfect", "Great", "Good", "Miss" };
            string[] values = {
                snapshot.MaxCombo.ToString(CultureInfo.InvariantCulture),
                snapshot.Perfect.ToString(CultureInfo.InvariantCulture),
                snapshot.Great.ToString(CultureInfo.InvariantCulture),
                snapshot.Good.ToString(CultureInfo.InvariantCulture),
                snapshot.Miss.ToString(CultureInfo.InvariantCulture)
            };
            float slot = (rect.width - 52) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                float x = rect.x + 26 + i * slot;
                Color labelColor = i == 4 ? new Color(.86f, .46f, .58f) : i == 0 ? gold : soft;
                GUI.Label(new Rect(x, rect.y + 255, slot, 26), labels[i], TextStyle(rect.width < 900 ? 11 : 13, labelColor, true));
                GUI.Label(new Rect(x, rect.y + 292, slot, 56), values[i], TextStyle(rect.width < 900 ? 31 : 37, labelColor, true, true));
            }
            Fill(new Rect(rect.x + 26, rect.y + 380, rect.width - 52, 1), new Color(.63f, .45f, .86f, .32f));
            GUI.Label(new Rect(rect.x + 26, rect.y + 405, rect.width - 52, 26),
                "PERFECT     GREAT     GOOD     MISS", TextStyle(10, new Color(.68f, .59f, .78f), true, true));
            GUI.Label(new Rect(rect.x + 26, rect.y + 445, rect.width - 52, 24),
                snapshot.Completed ? "完整演奏 · 结算完成" : "本局提前结束 · 评级按当前成绩计算",
                TextStyle(12, soft, true));
        }

        private static string ResultScore(decimal score)
        {
            return score <= 0 ? "0" : PlayerScoringSession.FormatScore(score);
        }

        private static void DrawFrame(Rect rect, Color border, Color fill)
        {
            Fill(rect, fill);
            Fill(new Rect(rect.x, rect.y, rect.width, 1), border);
            Fill(new Rect(rect.x, rect.yMax - 1, rect.width, 1), border);
            Fill(new Rect(rect.x, rect.y, 1, rect.height), border);
            Fill(new Rect(rect.xMax - 1, rect.y, 1, rect.height), border);
            Fill(new Rect(rect.x + 8, rect.y + 8, 20, 1), border);
            Fill(new Rect(rect.x + 8, rect.y + 8, 1, 20), border);
            Fill(new Rect(rect.xMax - 28, rect.yMax - 9, 20, 1), border);
            Fill(new Rect(rect.xMax - 9, rect.yMax - 28, 1, 20), border);
        }

        private GUIStyle ResultButtonStyle(int size, Color color)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = chineseFont,
                fontSize = size,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = color },
                hover = { textColor = Color.white },
                active = { textColor = color }
            };
            return style;
        }

        private static bool DrawResultButton(Rect rect, string label, GUIStyle style)
        {
            DrawFrame(rect, new Color(.82f, .64f, .36f, .70f), new Color(.20f, .10f, .28f, .92f));
            return GUI.Button(rect, label, style);
        }
    }
}
