using UnityEngine;

namespace PveEnvironment
{
    [DisallowMultipleComponent]
    public sealed class PveAmbientSpriteAnimator : MonoBehaviour
    {
        public enum AnimationMode
        {
            CandleFlame,
            StarTwinkle
        }

        [SerializeField] private AnimationMode mode;
        [SerializeField] private float seed;
        [SerializeField] private float speed = 1f;
        [SerializeField] private float minimumAlpha = 0.2f;
        [SerializeField] private float maximumAlpha = 0.9f;
        [SerializeField] private float swayDegrees = 4f;
        [SerializeField] private Vector3 designedScale = Vector3.one;

        private SpriteRenderer spriteRenderer;
        private Vector3 designedPosition;
        private Color designedColor;

        public void Configure(
            AnimationMode animationMode,
            float animationSeed,
            float animationSpeed,
            float minAlpha,
            float maxAlpha,
            float maxSwayDegrees,
            Vector3 baseScale)
        {
            mode = animationMode;
            seed = animationSeed;
            speed = animationSpeed;
            minimumAlpha = minAlpha;
            maximumAlpha = maxAlpha;
            swayDegrees = maxSwayDegrees;
            designedScale = baseScale;
            CacheInitialState();
        }

        private void Awake()
        {
            CacheInitialState();
        }

        private void OnEnable()
        {
            CacheInitialState();
        }

        private void CacheInitialState()
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
            designedPosition = transform.localPosition;
            if (designedScale == Vector3.zero)
                designedScale = transform.localScale;
            if (spriteRenderer != null)
                designedColor = spriteRenderer.color;
        }

        private void Update()
        {
            if (spriteRenderer == null)
                return;

            var time = Time.time;
            if (mode == AnimationMode.CandleFlame)
                AnimateCandle(time);
            else
                AnimateStar(time);
        }

        private void AnimateCandle(float time)
        {
            var slowNoise = Mathf.PerlinNoise(seed * 0.173f, time * speed);
            var fastNoise = Mathf.PerlinNoise(seed * 0.391f, time * speed * 2.7f);
            var brightness = Mathf.Clamp01(slowNoise * 0.72f + fastNoise * 0.28f);

            SetAlpha(Mathf.Lerp(minimumAlpha, maximumAlpha, brightness));
            transform.localScale = new Vector3(
                designedScale.x * Mathf.Lerp(0.9f, 1.07f, fastNoise),
                designedScale.y * Mathf.Lerp(0.82f, 1.15f, slowNoise),
                designedScale.z);
            transform.localRotation = Quaternion.Euler(
                0f,
                0f,
                Mathf.Lerp(-swayDegrees, swayDegrees, slowNoise));
            transform.localPosition = designedPosition +
                                      Vector3.right * Mathf.Lerp(-0.025f, 0.025f, fastNoise);
        }

        private void AnimateStar(float time)
        {
            var cycle = Mathf.Repeat(time * speed + seed, 1f);
            var pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(cycle * Mathf.PI)), 7f);
            var shimmer = Mathf.Lerp(0.82f, 1f, Mathf.PerlinNoise(seed, time * 1.9f));
            pulse *= shimmer;

            SetAlpha(Mathf.Lerp(minimumAlpha, maximumAlpha, pulse));
            var scale = Mathf.Lerp(0.58f, 1.12f, pulse);
            transform.localScale = designedScale * scale;
            transform.localRotation = Quaternion.Euler(0f, 0f, (time * 7f + seed * 31f) % 360f);
            transform.localPosition = designedPosition;
        }

        private void SetAlpha(float alpha)
        {
            var color = designedColor;
            color.a = alpha;
            spriteRenderer.color = color;
        }
    }
}
