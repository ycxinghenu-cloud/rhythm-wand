using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PveEnvironment
{
    /// <summary>Floating magic HUD typography and plain prototype debug controls.</summary>
    internal sealed class PveBattleUi
    {
        internal static readonly Color Gold = new Color32(216, 181, 108, 255);
        internal static readonly Color Cream = new Color32(255, 240, 199, 255);
        internal static readonly Color Muted = new Color32(194, 177, 206, 255);
        internal Font Font { get; }
        internal Font HeadingFont { get; }
        internal Font NumberFont { get; }
        private TMP_FontAsset hudFont;
        private readonly bool plain;
        internal bool Chinese => false;
        internal PveBattleUi(bool plain = false)
        {
            this.plain = plain;
            // Bundled fonts keep the Windows player and Editor visually consistent.
            // Replace these Resources paths to change the battle typography.
            Font = Resources.Load<Font>("BattleFonts/Spectral-Regular")
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            HeadingFont = Resources.Load<Font>("BattleFonts/CinzelDecorative-Regular") ?? Font;
            NumberFont = Resources.Load<Font>("BattleFonts/CinzelDecorative-Bold") ?? HeadingFont;
            if (plain) Font = HeadingFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        internal string Local(string chinese, string english) => Chinese ? chinese : english;
        internal TextMeshProUGUI HudText(Transform parent, string name, string value, float x, float y,
            float w, float h, float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            if (hudFont == null) hudFont = Resources.Load<TMP_FontAsset>("BattleFonts/CinzelDecorative-Bold-SDF");
            if (hudFont == null) throw new System.InvalidOperationException("Missing battle SDF font. Run PVE Environment/Common/Prepare Crisp HUD Font.");
            var text = Rect(parent, name, x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = hudFont;
            text.fontSharedMaterial = hudFont.material;
            text.fontSize = size;
            text.text = value;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Truncate;
            text.richText = false;
            text.raycastTarget = false;
            text.extraPadding = true;
            // SDF renders the glyph edge directly; do not add the legacy duplicate-glyph Shadow.
            return text;
        }
        internal static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h); return rect;
        }
        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        internal static void Ornament(Transform parent, float x, float y, float w, float h, bool seal = false)
        {
            var graphic = Rect(parent, "GoldOrnament", x, y, w, h).gameObject.AddComponent<PveArcaneGraphic>();
            graphic.color = Gold; graphic.raycastTarget = false; graphic.seal = seal;
        }
        internal static RectTransform Panel(Transform parent, string name, float x, float y, float w, float h, bool raycast = false)
        {
            var rect = Rect(parent, name, x, y, w, h);
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color32(30, 30, 30, 240); image.raycastTarget = raycast;
            return rect;
        }
        internal Text Text(Transform parent, string name, string value, float x, float y, float w, float h, int size = 20, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, bool heading = false)
        {
            var text = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Text>();
            text.font = heading ? HeadingFont : Font; text.fontSize = size; text.text = value;
            text.color = plain ? new Color32(235, 235, 235, 255) : color ?? Cream;
            text.alignment = align; text.raycastTarget = false; text.supportRichText = false;
            if (!plain)
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0, 0, 0, .65f); shadow.effectDistance = new Vector2(0, -1.5f);
            }
            return text;
        }
        internal Button Button(Transform parent, string name, string label, float x, float y, float w, float h = 44)
        {
            var rect = Panel(parent, name, x, y, w, h, true);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<Image>();
            // Flat neutral controls for prototype debugging.
            button.targetGraphic.color = Color.white;
            var colors = button.colors;
            colors.normalColor = new Color32(65, 65, 65, 255); colors.highlightedColor = new Color32(85, 85, 85, 255);
            colors.pressedColor = new Color32(45, 45, 45, 255); colors.selectedColor = colors.normalColor;
            colors.disabledColor = new Color32(38, 38, 38, 255); button.colors = colors;
            var caption = Text(rect, "Label", label, 8, 0, w - 16, h, 18, null, TextAnchor.MiddleCenter);
            caption.resizeTextForBestFit = true; caption.resizeTextMinSize = 14; caption.resizeTextMaxSize = 18;
            return button;
        }
        internal InputField Input(Transform parent, string name, float x, float y, float w, int digits)
        {
            var rect = Panel(parent, name, x, y, w, 46, true);
            var input = rect.gameObject.AddComponent<InputField>(); input.targetGraphic = rect.GetComponent<Image>();
            input.textComponent = Text(rect, "Value", "0", 14, 0, w - 28, 46, 23);
            input.contentType = InputField.ContentType.IntegerNumber; input.characterLimit = digits;
            input.lineType = InputField.LineType.SingleLine; input.text = "0";
            rect.GetComponent<Image>().color = new Color32(50, 50, 50, 255);
            input.selectionColor = new Color(.5f, .5f, .5f, .7f); input.caretColor = Color.white; input.customCaretColor = true;
            return input;
        }
    }
}
