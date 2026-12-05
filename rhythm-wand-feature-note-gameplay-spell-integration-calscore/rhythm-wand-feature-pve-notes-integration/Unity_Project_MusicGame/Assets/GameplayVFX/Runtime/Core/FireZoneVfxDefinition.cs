using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    [CreateAssetMenu(menuName = "Gameplay VFX/Fire Zone Definition", fileName = "VFXDef_FireZone")]
    public sealed class FireZoneVfxDefinition : SpellVfxDefinition
    {
        [Header("Timing")]
        [Min(0f)] public float chargeDuration = 0.18f;
        [Min(0.01f)] public float travelDuration = 0.38f;
        [Min(0.1f)] public float zoneDuration = 2.8f;
        [Min(0f)] public float fadeDuration = 0.8f;

        [Header("Zone")]
        [Min(0.1f)] public float radius = 1.4f;
        [Min(1f)] public float flameRate = 58f;
        [Min(0f)] public float innerFlameRate = 28f;
        [Min(0f)] public float sparkRate = 22f;
        [Min(0f)] public float smokeRate = 5f;

        [Header("Casting and impact")]
        [Min(0.01f)] public float projectileSize = 0.24f;
        [Min(0.01f)] public float trailWidth = 0.22f;
        [Min(0.005f)] public float trailCoreWidth = 0.075f;
        [Min(0f)] public float projectileFlameRate = 44f;
        [Min(0f)] public float projectileSparkRate = 58f;
        [Min(0f)] public float arcHeight = 0.65f;
        [Min(0.05f)] public float impactSize = 1.2f;
        [Min(0.1f)] public float shockwaveSize = 2.1f;

        private void OnEnable()
        {
            spellId = SpellVfxId.FireZone;
        }
    }
}
