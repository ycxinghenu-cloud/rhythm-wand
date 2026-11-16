using UnityEngine;

namespace PveEnvironment
{
    [DisallowMultipleComponent]
    public sealed class PveBossFrameAnimator : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer targetRenderer;
        [SerializeField] private Sprite[] frames;
        [SerializeField, Min(0.1f)] private float framesPerSecond = 15f;
        [SerializeField] private bool loop = true;

        private float startTime;

        public int FrameCount => frames == null ? 0 : frames.Length;
        public float FramesPerSecond => framesPerSecond;

        public void Configure(SpriteRenderer renderer, Sprite[] animationFrames, float fps, bool shouldLoop)
        {
            targetRenderer = renderer;
            frames = animationFrames;
            framesPerSecond = Mathf.Max(0.1f, fps);
            loop = shouldLoop;
            startTime = Time.time;
            ShowFirstFrame();
        }

        private void OnEnable()
        {
            startTime = Time.time;
            ShowFirstFrame();
        }

        private void Update()
        {
            if (targetRenderer == null || frames == null || frames.Length == 0)
                return;

            var rawIndex = Mathf.FloorToInt((Time.time - startTime) * framesPerSecond);
            var frameIndex = loop
                ? rawIndex % frames.Length
                : Mathf.Min(rawIndex, frames.Length - 1);
            targetRenderer.sprite = frames[frameIndex];
        }

        private void ShowFirstFrame()
        {
            if (targetRenderer != null && frames != null && frames.Length > 0)
                targetRenderer.sprite = frames[0];
        }
    }
}
