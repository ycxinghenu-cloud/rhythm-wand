using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    [CreateAssetMenu(menuName = "Gameplay VFX/Rune Beam Definition", fileName = "VFXDef_RuneBeam")]
    public sealed class RuneBeamVfxDefinition : SpellVfxDefinition
    {
        [Header("Timing")]
        [Min(0f)] public float chargeDuration = 0.1f;
        [Min(0.01f)] public float travelDuration = 0.26f;
        [Min(0f)] public float lingerDuration = 0.62f;

        [Header("Laser bolt")]
        [Min(0.01f)] public float projectileSize = 0.16f;
        [Min(0.05f)] public float boltLength = 0.78f;
        [Min(0.01f)] public float trailDuration = 0.11f;
        [Min(0.001f)] public float coreTrailWidth = 0.08f;
        [Min(0.001f)] public float glowTrailWidth = 0.26f;
        [Min(1f)] public float auraWidthMultiplier = 2.35f;
        [Range(0.01f, 1f)] public float auraOpacity = 0.34f;
        [Min(0f)] public float arcHeight = 0.18f;
        [Min(0.01f)] public float impactSize = 0.68f;
        [Min(0.01f)] public float shockwaveSize = 1.05f;
        public int impactSortingOrder = 145;

        [Header("Lightning tear impact")]
        [Min(0.05f)] public float impactScarLength = 1.35f;
        [Min(0.005f)] public float impactScarWidth = 0.065f;
        [Range(2, 6)] public int impactScarBranches = 4;
        [Range(0f, 0.45f)] public float impactScarJitter = 0.16f;
        [Min(0.01f)] public float impactScarRevealDuration = 0.09f;

        private void OnEnable()
        {
            spellId = SpellVfxId.RuneBeam;
        }
    }
}
