using System;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        public event Action RoundReset;
        public float BossDamagedScoreRatio => chart?.boss?.damagedScoreRatio ?? 0f;

        public NoteScoreTotals GetScoreTotals(int playerIndex) => scores[playerIndex].Totals;
    }
}
