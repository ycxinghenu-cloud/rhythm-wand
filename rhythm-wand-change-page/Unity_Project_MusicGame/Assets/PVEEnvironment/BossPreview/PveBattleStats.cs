using System;
using UnityEngine;

namespace PveEnvironment
{
    /// <summary>Display data only. Gameplay owns all scoring and combo rules. Call on Unity's main thread.</summary>
    [DisallowMultipleComponent]
    public sealed class PveBattleStats : MonoBehaviour
    {
        public decimal Score { get; private set; }
        public int Combo { get; private set; }
        public event Action<decimal, int> Changed;

        public void SetScore(decimal value) => SetValues(value, Combo);
        public void SetCombo(int value) => SetValues(Score, value);
        public void ResetRound() => SetValues(0, 0);
        public void SetValues(decimal score, int combo)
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
