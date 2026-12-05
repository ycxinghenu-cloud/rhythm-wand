using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment
{
    [DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
    public sealed class PveBossHitFeedback : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float flashDuration = 0.18f;
        [SerializeField, Range(0, 1)] private float redStrength = 0.60f;
        [SerializeField, Min(0)] private float shakeDistance = 0.06f;
        [SerializeField, Min(1)] private int fireHitCount = 6;
        [SerializeField, Min(0.2f)] private float fireHitInterval = 0.32f;
        [SerializeField] private ParticleSystem flames;
        [SerializeField] private Text normalAttackLabel;
        [SerializeField] private Text fireAttackLabel;

        private static readonly int HitAmount = Shader.PropertyToID("_HitAmount");
        private SpriteRenderer spriteRenderer;
        private MaterialPropertyBlock properties;
        private Vector3 restPosition;
        private bool flashing, burning;
        private float hitStarted, nextFireHit;
        private int remainingFireHits;
        private Font chineseFont;

        public bool IsFlashing => flashing;
        public bool IsBurning => burning;
        public int DeliveredHitCount { get; private set; }

        public void Configure(ParticleSystem fire, Text normalLabel, Text fireLabel)
        {
            flames = fire;
            normalAttackLabel = normalLabel;
            fireAttackLabel = fireLabel;
        }

        private void Awake()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            properties = new MaterialPropertyBlock();
            // Use an installed CJK font in this Windows preview, with English
            // serialized labels as a portable fallback when none is available.
            var installed = Font.GetOSInstalledFontNames();
            foreach (var candidate in new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "PingFang SC" })
            {
                if (System.Array.IndexOf(installed, candidate) < 0) continue;
                chineseFont = Font.CreateDynamicFontFromOSFont(candidate, 22);
                if (normalAttackLabel != null) { normalAttackLabel.font = chineseFont; normalAttackLabel.text = "普通攻击"; }
                if (fireAttackLabel != null) { fireAttackLabel.font = chineseFont; fireAttackLabel.text = "火焰连续攻击"; }
                break;
            }
        }

        public void PlayNormalAttack()
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            Pulse();
        }

        public void PlayFireAttack() => PlayFireAttack(true);

        // Imported fire owns its particles; reuse only the red/shake sequence.
        public void PlayFireAttack(bool showLegacyFlames)
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return;
            // Restart a single sequence on repeated clicks, never stack timers.
            remainingFireHits = Mathf.Max(1, fireHitCount) - 1;
            burning = true;
            nextFireHit = Time.time + fireHitInterval;
            if (flames != null && showLegacyFlames)
            {
                flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var bounds = spriteRenderer.sprite.bounds;
                flames.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.12f, -0.02f);
                var shape = flames.shape;
                shape.scale = new Vector3(bounds.size.x * 0.65f, bounds.size.y * 0.18f, 0.01f);
                flames.Play(true);
                flames.Emit(16);
            }
            else if (flames != null) flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Pulse();
        }

        public void DetachPreviewLabels() { normalAttackLabel = null; fireAttackLabel = null; }

        public void StopFeedback()
        {
            if (flashing) transform.localPosition = restPosition;
            flashing = burning = false;
            remainingFireHits = 0;
            SetRed(0);
            if (flames != null) flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void Pulse()
        {
            if (!flashing) restPosition = transform.localPosition;
            hitStarted = Time.time;
            flashing = true;
            DeliveredHitCount++;
            SetRed(redStrength);
        }

        private void Update()
        {
            if (!burning || Time.time < nextFireHit) return;
            if (remainingFireHits > 0)
            {
                remainingFireHits--;
                nextFireHit = Time.time + fireHitInterval;
                Pulse();
            }
            else
            {
                burning = false;
                if (flames != null) flames.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void LateUpdate()
        {
            if (!flashing) return;
            var age = Time.time - hitStarted;
            if (age >= flashDuration)
            {
                flashing = false;
                transform.localPosition = restPosition;
                SetRed(0);
                return;
            }
            var fade = 1 - age / flashDuration;
            SetRed(redStrength * Mathf.Min(1, fade * 2));
            transform.localPosition = restPosition + new Vector3(
                Mathf.Sin(age * 155), Mathf.Sin(age * 113) * 0.45f, 0) * (shakeDistance * fade);
        }

        private void SetRed(float amount)
        {
            if (spriteRenderer == null) return;
            properties ??= new MaterialPropertyBlock();
            spriteRenderer.GetPropertyBlock(properties);
            properties.SetFloat(HitAmount, amount);
            spriteRenderer.SetPropertyBlock(properties);
        }

        private void OnDisable()
        {
            StopFeedback();
        }

        private void OnDestroy()
        {
            if (chineseFont != null) Destroy(chineseFont);
        }
    }
}
