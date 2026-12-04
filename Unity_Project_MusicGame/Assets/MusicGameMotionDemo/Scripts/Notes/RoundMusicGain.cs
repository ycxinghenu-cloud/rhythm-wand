using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class RoundMusicGain : MonoBehaviour
    {
        // The source plays at unity gain. This gives twice its former 0.55 level.
        private const float Gain = 1.10f;
        private const float PeakThreshold = .97f;

        private void OnAudioFilterRead(float[] samples, int channels)
        {
            for (int i = 0; i < samples.Length; ++i)
            {
                float sample = samples[i] * Gain;
                float excess = System.Math.Abs(sample) - PeakThreshold;
                if (excess > 0)
                {
                    // Roll occasional transients into the headroom above the threshold.
                    float peak = PeakThreshold + excess / (1f + excess / (1f - PeakThreshold));
                    sample = sample < 0f ? -peak : peak;
                }
                samples[i] = sample;
            }
        }
    }
}
