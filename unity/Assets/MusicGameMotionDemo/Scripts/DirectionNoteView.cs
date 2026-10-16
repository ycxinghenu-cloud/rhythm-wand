using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo
{
    public enum DirectionNoteState
    {
        Pending,
        Success,
        Failed
    }

    public sealed class DirectionNoteView : MonoBehaviour
    {
        private Text arrowText;
        private RectTransform rectTransform;

        public void Configure(Direction8 direction, Font font)
        {
            rectTransform = GetComponent<RectTransform>();
            arrowText = gameObject.AddComponent<Text>();
            arrowText.font = font;
            // LegacyRuntime.ttf is guaranteed to contain ASCII but may not contain
            // Unicode arrows. Use an ASCII caret and rotate the UI object instead.
            arrowText.text = "^";
            arrowText.fontSize = 58;
            arrowText.alignment = TextAnchor.MiddleCenter;
            arrowText.horizontalOverflow = HorizontalWrapMode.Overflow;
            arrowText.verticalOverflow = VerticalWrapMode.Overflow;
            arrowText.color = Color.white;
            rectTransform.sizeDelta = new Vector2(80f, 80f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.localRotation = Quaternion.Euler(0f, 0f, ((int)direction * 45f) - 90f);
        }

        public void SetProgress(float progress, float topAnchor, float judgeAnchor)
        {
            progress = Mathf.Clamp01(progress);
            var anchorY = Mathf.Lerp(topAnchor, judgeAnchor, progress);
            rectTransform.anchorMin = new Vector2(0.5f, anchorY);
            rectTransform.anchorMax = new Vector2(0.5f, anchorY);
            rectTransform.anchoredPosition = Vector2.zero;
        }

        public void SetState(DirectionNoteState state)
        {
            if (arrowText == null) return;
            arrowText.color = state == DirectionNoteState.Success
                ? new Color(0.25f, 1f, 0.35f)
                : state == DirectionNoteState.Failed ? new Color(1f, 0.2f, 0.2f) : Color.white;
        }
    }
}
