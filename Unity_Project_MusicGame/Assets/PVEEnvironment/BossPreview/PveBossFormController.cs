using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PveBossFrameAnimator), typeof(SpriteRenderer))]
    public sealed class PveBossFormController : MonoBehaviour
    {
        [SerializeField] private Sprite[] normalFrames;
        [SerializeField] private Sprite[] damagedFrames;
        [SerializeField] private string bossDisplayName;
        [SerializeField, Min(0.1f)] private float framesPerSecond = 15f;
        [SerializeField] private bool isDamaged;
        [SerializeField] private Button normalButton;
        [SerializeField] private Button damagedButton;
        [SerializeField] private Text statusText;

        public bool IsDamaged => isDamaged;
        public bool UsesNormalForDamaged => damagedFrames == null || damagedFrames.Length == 0;
        public int NormalFrameCount => normalFrames == null ? 0 : normalFrames.Length;
        public int DamagedFrameCount => UsesNormalForDamaged ? NormalFrameCount : damagedFrames.Length;

        public void Configure(Sprite[] normal, Sprite[] damaged, string displayName, float fps = 15f)
        {
            normalFrames = normal;
            damagedFrames = damaged;
            bossDisplayName = displayName;
            framesPerSecond = Mathf.Max(0.1f, fps);
            isDamaged = false;
            ApplyForm();
        }

        public void BindControls(Button normal, Button damaged, Text status)
        {
            normalButton = normal;
            damagedButton = damaged;
            statusText = status;
            RefreshControls();
        }

        private void OnEnable() => ApplyForm();

        public void SetNormalForm() => SetForm(false);
        public void SetDamagedForm() => SetForm(true);
        public void ToggleForm() => SetForm(!isDamaged);

        private void SetForm(bool damaged)
        {
            isDamaged = damaged;
            ApplyForm();
        }

        private void ApplyForm()
        {
            if (NormalFrameCount == 0)
                return;
            var selected = isDamaged && !UsesNormalForDamaged ? damagedFrames : normalFrames;
            GetComponent<PveBossFrameAnimator>().Configure(GetComponent<SpriteRenderer>(), selected, framesPerSecond, true);
            RefreshControls();
        }

        private void RefreshControls()
        {
            if (normalButton != null)
                normalButton.interactable = isDamaged;
            if (damagedButton != null)
                damagedButton.interactable = !isDamaged;
            if (statusText != null)
            {
                var form = isDamaged ? "BATTLE DAMAGED" : "NORMAL";
                if (isDamaged && UsesNormalForDamaged)
                    form += " (placeholder)";
                statusText.text = $"{bossDisplayName}  |  {form}";
            }
        }
    }
}
