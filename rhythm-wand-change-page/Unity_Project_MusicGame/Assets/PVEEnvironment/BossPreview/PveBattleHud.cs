using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PveEnvironment
{
    public sealed class PveBattleHud : MonoBehaviour
    {
        private PveBattleStats playerOne, playerTwo;
        private GameObject singleDisplay, dualDisplay;
        private PlayerDisplay solo, left, right;
        public bool IsSinglePlayerVisible => singleDisplay != null && singleDisplay.activeSelf;
        public bool IsDualPlayerVisible => dualDisplay != null && dualDisplay.activeSelf;
        public bool IsVisible => IsSinglePlayerVisible || IsDualPlayerVisible;
        public string DisplayedScore => solo?.Score.text ?? "";
        public string DisplayedCombo => solo?.Combo.text ?? "";
        public string DisplayedPlayerTwoScore => right?.Score.text ?? "";
        public string DisplayedPlayerTwoCombo => right?.Combo.text ?? "";

        internal void Initialize(Transform canvas, PveBattleUi ui, PveBattleStats first, PveBattleStats second)
        {
            playerOne = first;
            playerTwo = second;
            var root = PveBattleUi.Rect(canvas, "SinglePlayerHUD", 0, 0, 0, 0);
            PveBattleUi.Stretch(root); singleDisplay = root.gameObject;
            var score = PveBattleUi.Rect(root, "ScoreCard", 40, 36, 460, 220);
            var ornament = PveBattleUi.Rect(score, "CelestialArc", -12, -10, 380, 210).gameObject.AddComponent<RawImage>();
            ornament.texture = Resources.Load<Texture2D>("BattleUI/ScoreCelestialArc");
            // Trim the transparent presentation margins through UVs, keeping the source artwork intact.
            ornament.uvRect = new Rect(.11f, .14f, .76f, .73f);
            ornament.raycastTarget = false;
            ornament.enabled = ornament.texture != null;
            ui.HudText(score, "Caption", "ROUND SCORE", 96, 29, 306, 34, 22, PveBattleUi.Gold);
            var scoreText = ui.HudText(score, "Score", "0", 96, 62, 306, 80, 52, PveBattleUi.Cream);
            scoreText.enableAutoSizing = true; scoreText.fontSizeMin = 18; scoreText.fontSizeMax = 52;
            var combo = PveBattleUi.Rect(root, "ComboCard", -320, 36, 280, 148);
            combo.anchorMin = combo.anchorMax = new Vector2(1, 1);
            ui.HudText(combo, "Caption", "COMBO", 22, 15, 236, 34, 22, PveBattleUi.Gold, TextAlignmentOptions.Center);
            var comboText = ui.HudText(combo, "Combo", "0", 22, 41, 236, 72, 54, PveBattleUi.Cream, TextAlignmentOptions.Center);
            comboText.enableAutoSizing = true; comboText.fontSizeMin = 22; comboText.fontSizeMax = 54;
            solo = new PlayerDisplay(scoreText, comboText);

            var split = PveBattleUi.Rect(canvas, "DualPlayerHUD", 0, 0, 0, 0);
            PveBattleUi.Stretch(split); dualDisplay = split.gameObject;
            var divider = PveBattleUi.Rect(split, "SceneDivider", 0, 0, 20, 0);
            divider.anchorMin = new Vector2(.5f, 0);
            divider.anchorMax = new Vector2(.5f, 1);
            divider.pivot = new Vector2(.5f, .5f);
            divider.offsetMin = new Vector2(-10, 24);
            divider.offsetMax = new Vector2(10, -24);
            var dividerGraphic = divider.gameObject.AddComponent<PveBattleDividerGraphic>();
            dividerGraphic.color = PveBattleUi.Gold;
            dividerGraphic.raycastTarget = false;
            left = CreateSplitDisplay(split, ui, "P1", 0, .5f);
            right = CreateSplitDisplay(split, ui, "P2", .5f, 1);
            playerOne.Changed += RenderPlayerOne;
            playerTwo.Changed += RenderPlayerTwo;
            RenderPlayerOne(playerOne.Score, playerOne.Combo);
            RenderPlayerTwo(playerTwo.Score, playerTwo.Combo);
            SetLayout(true, false);
        }
        private static PlayerDisplay CreateSplitDisplay(RectTransform parent, PveBattleUi ui, string id, float minX, float maxX)
        {
            var viewport = PveBattleUi.Rect(parent, id, 0, 0, 0, 0);
            viewport.anchorMin = new Vector2(minX, 0);
            viewport.anchorMax = new Vector2(maxX, 1);
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            ui.HudText(viewport, "PlayerLabel", id == "P1" ? "PLAYER 1" : "PLAYER 2", 24, 20, 240, 28, 18, PveBattleUi.Gold);

            var score = PveBattleUi.Rect(viewport, "ScoreCard", 16, 56, 360, 180);
            var ornament = PveBattleUi.Rect(score, "CelestialArc", -10, -8, 304, 168).gameObject.AddComponent<RawImage>();
            ornament.texture = Resources.Load<Texture2D>("BattleUI/ScoreCelestialArc");
            ornament.uvRect = new Rect(.11f, .14f, .76f, .73f);
            ornament.raycastTarget = false;
            ornament.enabled = ornament.texture != null;
            ui.HudText(score, "Caption", "ROUND SCORE", 77, 23, 245, 32, 20, PveBattleUi.Gold);
            var scoreText = ui.HudText(score, "Score", "0", 77, 50, 245, 64, 44, PveBattleUi.Cream);
            scoreText.enableAutoSizing = true; scoreText.fontSizeMin = 16; scoreText.fontSizeMax = 44;

            var combo = PveBattleUi.Rect(viewport, "ComboCard", -212, 56, 196, 132);
            combo.anchorMin = combo.anchorMax = new Vector2(1, 1);
            ui.HudText(combo, "Caption", "COMBO", 12, 12, 172, 32, 20, PveBattleUi.Gold, TextAlignmentOptions.Center);
            var comboText = ui.HudText(combo, "Combo", "0", 12, 36, 172, 64, 46, PveBattleUi.Cream, TextAlignmentOptions.Center);
            comboText.enableAutoSizing = true; comboText.fontSizeMin = 18; comboText.fontSizeMax = 46;
            return new PlayerDisplay(scoreText, comboText);
        }
        public void SetLayout(bool singlePlayer, bool visible)
        {
            singleDisplay.SetActive(visible && singlePlayer);
            dualDisplay.SetActive(visible && !singlePlayer);
        }
        private void RenderPlayerOne(decimal score, int combo) { solo.Render(score, combo); left.Render(score, combo); }
        private void RenderPlayerTwo(decimal score, int combo) => right.Render(score, combo);
        private void Update()
        {
            solo?.Tick(); left?.Tick(); right?.Tick();
        }
        private void OnDestroy()
        {
            if (playerOne != null) playerOne.Changed -= RenderPlayerOne;
            if (playerTwo != null) playerTwo.Changed -= RenderPlayerTwo;
        }
        private sealed class PlayerDisplay
        {
            internal readonly TextMeshProUGUI Score, Combo;
            private float pulse;
            internal PlayerDisplay(TextMeshProUGUI score, TextMeshProUGUI combo) { Score = score; Combo = combo; }
            internal void Render(decimal score, int combo)
            {
                Score.text = System.Math.Round(score,2,System.MidpointRounding.AwayFromZero).ToString("0.00",CultureInfo.InvariantCulture);
                Combo.text = combo.ToString(CultureInfo.InvariantCulture);
                pulse = 1;
            }
            internal void Tick()
            {
                pulse = Mathf.MoveTowards(pulse, 0, Time.unscaledDeltaTime * 3);
                Score.color = Combo.color = Color.Lerp(PveBattleUi.Cream, Color.white, pulse);
            }
        }
    }
}
