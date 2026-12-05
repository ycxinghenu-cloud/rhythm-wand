using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    [CreateAssetMenu(menuName = "Gameplay VFX/Heal Definition", fileName = "VFXDef_Heal")]
    public sealed class HealVfxDefinition : SpellVfxDefinition
    {
        [Header("Heal")]
        [Min(0.1f)] public float healDuration = 2.4f;
        [Min(0f)] public float fadeDuration = 0.5f;
        [Min(0.1f)] public float radius = 0.9f;
        [Min(1f)] public float moteRate = 28f;
        [Min(1)] public int bottomMoteCount = 28;
        [Range(0.02f, 0.35f)] public float bottomMoteHeight = 0.18f;
        [Range(0f, 1f)] public float bottomMoteOpacity = 0.62f;
        [Range(0f, 0.4f)] public float screenEdgeOpacity = 0.13f;
        public Vector2 ellipseRadius = new Vector2(0.5f, 0.43f);
        [Range(0f, 1.5f)] public float clearViewThreshold = 0.72f;
        [Range(0.1f, 2f)] public float fullEdgeThreshold = 1.3f;
        [Min(1)] public int screenCrossCount = 10;
        [Range(0f, 1f)] public float screenCrossOpacity = 0.48f;

        private void OnEnable()
        {
            spellId = SpellVfxId.Heal;
        }
    }
}
