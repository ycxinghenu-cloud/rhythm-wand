using System;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private Func<int, NoteScoreTotals> scoreTotalsProvider;
        public event Action RoundReset;
        public float BossDamagedScoreRatio => chart?.boss?.damagedScoreRatio ?? 0;

        /// <summary>New scoring adapter supplies its actual score (including
        /// awarded bonuses) AND fixed full-song theoretical maximum together.
        /// Index 0=P1, 1=P2. Return default while unavailable; null restores the
        /// legacy provider. RoundReset is emitted after every chart/round reset.</summary>
        public void SetScoreTotalsProvider(Func<int, NoteScoreTotals> provider) => scoreTotalsProvider = provider;

        public NoteScoreTotals GetScoreTotals(int playerIndex)
        {
            if (playerIndex < 0 || playerIndex >= scores.Length)
                throw new ArgumentOutOfRangeException(nameof(playerIndex));
            if (scoreTotalsProvider != null) return scoreTotalsProvider(playerIndex);
            // Compatibility with the currently installed 300/200/100 scorer.
            // Do not divide legacy points by the new scorer's theoretical max.
            return new NoteScoreTotals(scores[playerIndex].Points,
                chart == null ? 0 : chart.notes.Length * (decimal)NoteScore.PointsFor(NoteGrade.Perfect));
        }
    }
}
