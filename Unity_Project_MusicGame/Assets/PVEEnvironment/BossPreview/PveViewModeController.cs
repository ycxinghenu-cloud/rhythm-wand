using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment
{
    [DisallowMultipleComponent]
    public sealed class PveViewModeController : MonoBehaviour
    {
        [SerializeField] private Camera primaryCamera;
        [SerializeField] private Camera secondaryCamera;
        [SerializeField] private SpriteRenderer background;
        [SerializeField] private Sprite splitBackground;
        [SerializeField] private Sprite singleBackground;
        [SerializeField] private Vector3 splitBackgroundScale = Vector3.one;
        [SerializeField] private GameObject[] splitOnlyDecorations;
        [SerializeField] private Text buttonLabel;
        [SerializeField] private bool singlePlayer;
        [SerializeField] private Transform bossAnchor;
        [SerializeField] private Vector3 bossAnchorBasePosition;
        [SerializeField] private Vector3 singleBossOffset;
        private Font chineseFont;
        private float lastAspect = -1;
        private float lastSize = -1;

        public bool IsSinglePlayer => singlePlayer;
        public event System.Action<bool> ModeChanged;
        public Sprite SingleBackground => singleBackground;
        public Sprite SplitBackground => splitBackground;

        public void Configure(Camera primary, Camera secondary, SpriteRenderer target,
            Sprite split, Sprite single, Vector3 splitScale, GameObject[] decorations, Text label)
        {
            primaryCamera = primary;
            secondaryCamera = secondary;
            background = target;
            splitBackground = split;
            singleBackground = single;
            splitBackgroundScale = splitScale;
            splitOnlyDecorations = decorations;
            buttonLabel = label;
            Apply();
        }

        private void Awake()
        {
            var installed = Font.GetOSInstalledFontNames();
            foreach (var candidate in new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "PingFang SC" })
            {
                if (System.Array.IndexOf(installed, candidate) < 0) continue;
                chineseFont = Font.CreateDynamicFontFromOSFont(candidate, 20);
                if (buttonLabel != null) buttonLabel.font = chineseFont;
                break;
            }
        }

        private void OnEnable() => Apply();
        public void ConfigureBossPlacement(Transform anchor, Vector3 singleOffset)
        {
            bossAnchor = anchor;
            bossAnchorBasePosition = anchor.localPosition;
            singleBossOffset = singleOffset;
            Apply();
        }
        public void ToggleMode() => SetSinglePlayer(!singlePlayer);
        public void SetSinglePlayer(bool single)
        {
            var changed = singlePlayer != single;
            singlePlayer = single;
            Apply();
            if (changed) ModeChanged?.Invoke(single);
        }

        private void Apply()
        {
            if (primaryCamera == null || secondaryCamera == null || background == null ||
                splitBackground == null || singleBackground == null) return;
            primaryCamera.enabled = true;
            primaryCamera.rect = singlePlayer ? new Rect(0, 0, 1, 1) : new Rect(0, 0, 0.5f, 1);
            secondaryCamera.rect = new Rect(0.5f, 0, 0.5f, 1);
            secondaryCamera.enabled = !singlePlayer;
            // Offset the parent so the animated child's hit/shake rest position
            // remains valid even when changing modes during an attack.
            if (bossAnchor != null)
                bossAnchor.localPosition = bossAnchorBasePosition + (singlePlayer ? singleBossOffset : Vector3.zero);
            background.sprite = singlePlayer ? singleBackground : splitBackground;
            if (singlePlayer) FitSingleBackground();
            else background.transform.localScale = splitBackgroundScale;
            if (splitOnlyDecorations != null)
                foreach (var item in splitOnlyDecorations)
                    if (item != null) item.SetActive(!singlePlayer);
            if (buttonLabel != null)
                buttonLabel.text = chineseFont != null
                    ? (singlePlayer ? "单人模式 → 双人模式" : "双人模式 → 单人模式")
                    : (singlePlayer ? "1 PLAYER > 2 PLAYERS" : "2 PLAYERS > 1 PLAYER");
        }

        private void LateUpdate()
        {
            if (singlePlayer && primaryCamera != null &&
                (!Mathf.Approximately(primaryCamera.aspect, lastAspect) ||
                 !Mathf.Approximately(primaryCamera.orthographicSize, lastSize))) FitSingleBackground();
        }

        private void FitSingleBackground()
        {
            if (singleBackground == null || background == null) return;
            lastAspect = primaryCamera.aspect;
            lastSize = primaryCamera.orthographicSize;
            var height = lastSize * 2;
            var size = singleBackground.bounds.size;
            var parentScale = background.transform.parent != null ? background.transform.parent.lossyScale : Vector3.one;
            var cover = Mathf.Max(height / (size.y * Mathf.Abs(parentScale.y)),
                height * lastAspect / (size.x * Mathf.Abs(parentScale.x)));
            background.transform.localScale = new Vector3(cover, cover, splitBackgroundScale.z);
        }

        private void OnDestroy()
        {
            if (chineseFont != null) Destroy(chineseFont);
        }
    }
}
