using System;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>One scheduled audio clock for both players, including pause/reconnect and restart.</summary>
    public sealed class MusicNoteClock : INoteClock
    {
        private readonly AudioSource source;
        private readonly Func<double> dspTime;
        private double position, scheduledAt;
        private bool paused = true;
        public double Duration { get; }
        public double RoundEnd { get; private set; }
        public double SongTime => Math.Min(RoundEnd,
            paused ? position : position + Math.Max(0, dspTime() - scheduledAt));

        public MusicNoteClock(AudioSource source, Func<double> dspTime = null)
        {
            if (!source || !source.clip) throw new ArgumentException("缺少本地音乐。");
            this.source = source;
            this.dspTime = dspTime ?? (() => AudioSettings.dspTime);
            Duration = (double)source.clip.samples / source.clip.frequency;
            RoundEnd = Duration;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0;
        }

        // Include time for the last note's judgement and feedback even after the clip ends.
        public void SetRoundEnd(double endSeconds)
        {
            if (double.IsNaN(endSeconds) || double.IsInfinity(endSeconds))
                throw new ArgumentOutOfRangeException(nameof(endSeconds));
            RoundEnd = Math.Max(Duration, endSeconds);
        }

        public void Reset()
        {
            source.Stop();
            source.timeSamples = 0;
            position = 0;
            paused = true;
        }

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            if (value)
            {
                position = SongTime;
                Debug.Log($"NOTE MUSIC PAUSE: chart={position:F3}s audio={(double)source.timeSamples/source.clip.frequency:F3}s wasPlaying={source.isPlaying}");
                source.Stop();
                paused = true;
            }
            else
            {
                scheduledAt = dspTime();
                if (position < Duration)
                {
                    // Give the audio and note clock the same scheduled start.
                    source.timeSamples = Mathf.Clamp((int)Math.Round(position * source.clip.frequency), 0, source.clip.samples - 1);
                    scheduledAt += .06;
                    source.PlayScheduled(scheduledAt);
                    Debug.Log($"NOTE MUSIC SCHEDULED: from={position:F3}s duration={Duration:F3}s");
                }
                paused = false;
            }
        }
    }
}
