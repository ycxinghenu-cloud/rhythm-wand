using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    [CreateAssetMenu(menuName = "Gameplay VFX/Protego Definition", fileName = "VFXDef_Protego")]
    public sealed class ProtegoVfxDefinition : SpellVfxDefinition
    {
        [Header("Protection view")]
        [Min(0.01f)] public float growDuration = 0.28f;
        [Min(0.1f)] public float shieldDuration = 2.2f;
        [Min(0f)] public float fadeDuration = 0.55f;
        [Min(0.05f)] public float sourceGlowSize = 0.62f;
        [Range(0f, 0.4f)] public float screenEdgeOpacity = 0.18f;
        public Vector2 ellipseRadius = new Vector2(0.5f, 0.43f);
        [Range(0f, 1.5f)] public float clearViewThreshold = 0.72f;
        [Range(0.1f, 2f)] public float fullEdgeThreshold = 1.3f;
        [Min(0.01f)] public float pulseSpeed = 2.2f;

        [Header("Shield hit feedback")]
        [Range(1, 8)] public int hitPointMinCount = 3;
        [Range(1, 8)] public int hitPointMaxCount = 5;
        [Min(0.1f)] public float hitRippleDuration = 0.78f;
        [Min(8f)] public float hitRippleMaxSize = 190f;
        [Min(1f)] public float hitPointSize = 9f;
        [Range(0f, 1f)] public float hitRippleOpacity = 0.82f;
        [Range(0f, 0.4f)] public float hitScreenMargin = 0.12f;
        [Range(2, 5)] public int hitRippleRingCount = 3;
        [Range(0.02f, 0.4f)] public float hitRippleRingDelay = 0.14f;

        [Header("Shield hit spiderweb cracks")]
        [Range(5, 12)] public int hitCrackBranches = 8;
        [Range(2, 4)] public int hitCrackSegmentsPerBranch = 3;
        [Range(1, 3)] public int hitCrackWebRings = 2;
        [Min(12f)] public float hitCrackRadius = 112f;
        [Min(0.5f)] public float hitCrackWidth = 2.2f;
        [Range(0f, 1f)] public float hitCrackOpacity = 0.78f;

        private void OnEnable()
        {
            spellId = SpellVfxId.Protego;
        }
    }
}
