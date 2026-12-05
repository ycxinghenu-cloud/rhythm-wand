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
        public double SongTime => paused ? position :
            Math.Min(Duration, position + Math.Max(0, dspTime() - scheduledAt));

        public MusicNoteClock(AudioSource source, Func<double> dspTime = null)
        {
            if (!source || !source.clip) throw new ArgumentException("缺少本地音乐。");
            this.source = source;
            this.dspTime = dspTime ?? (() => AudioSettings.dspTime);
            Duration = (double)source.clip.samples / source.clip.frequency;
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0;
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
                // Seek to the frozen sample before scheduling. The note clock waits for the same start.
                source.timeSamples = Mathf.Clamp((int)Math.Round(position * source.clip.frequency), 0, source.clip.samples - 1);
                scheduledAt = dspTime() + .06;
                source.PlayScheduled(scheduledAt);
                paused = false;
                Debug.Log($"NOTE MUSIC SCHEDULED: from={position:F3}s duration={Duration:F3}s");
            }
        }
    }
}
