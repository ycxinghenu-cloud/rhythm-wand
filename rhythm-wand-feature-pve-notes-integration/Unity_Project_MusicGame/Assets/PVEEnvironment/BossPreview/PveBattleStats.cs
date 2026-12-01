using System;
using UnityEngine;

namespace PveEnvironment
{
    /// <summary>Display data only. Gameplay owns all scoring and combo rules. Call on Unity's main thread.</summary>
    [DisallowMultipleComponent]
    public sealed class PveBattleStats : MonoBehaviour
    {
        public long Score { get; private set; }
        public int Combo { get; private set; }
        public event Action<long, int> Changed;

        public void SetScore(long value) => SetValues(value, Combo);
        public void SetCombo(int value) => SetValues(Score, value);
        public void ResetRound() => SetValues(0, 0);
        public void SetValues(long score, int combo)
        {
            score = Math.Max(0, score);
            combo = Math.Max(0, combo);
            if (score == Score && combo == Combo) return;
            Score = score;
            Combo = combo;
            Changed?.Invoke(Score, Combo);
        }
    }
}
