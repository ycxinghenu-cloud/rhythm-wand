using System;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Both values must come from the same scoring system and round.
    /// TheoreticalMaxScore is the fixed full-song Perfect score, including bonuses
    /// when the new scoring service is installed. Default values mean not ready.</summary>
    public readonly struct NoteScoreTotals
    {
        public readonly decimal TotalScore;
        public readonly decimal TheoreticalMaxScore;
        public NoteScoreTotals(decimal totalScore, decimal theoreticalMaxScore)
        { TotalScore = totalScore; TheoreticalMaxScore = theoreticalMaxScore; }
    }

    /// <summary>A per-player milestone, latched until a new chart/round. It never
    /// awards points or decides spell quality, and has no dependency on VFX.</summary>
    public sealed class NoteBossProgress
    {
        private decimal threshold;
        public bool IsReached { get; private set; }

        public void Reset(float damagedScoreRatio)
        {
            if (!NoteChart.Finite(damagedScoreRatio) || damagedScoreRatio < 0 || damagedScoreRatio > 1)
                throw new ArgumentOutOfRangeException(nameof(damagedScoreRatio));
            threshold = (decimal)damagedScoreRatio;
            IsReached = false;
        }

        public void Observe(NoteScoreTotals totals)
        {
            if (!IsReached && threshold > 0 && totals.TotalScore >= 0 && totals.TheoreticalMaxScore > 0 &&
                totals.TotalScore >= totals.TheoreticalMaxScore * threshold)
                IsReached = true;
        }
    }
}
