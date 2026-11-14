using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    public abstract class SpellVfxDefinition : ScriptableObject
    {
        [Header("Identity")]
        public SpellVfxId spellId;
        public GameObject prefab;

        [Header("Shared defaults")]
        public Color defaultColor = Color.white;
        [Min(0.01f)] public float defaultIntensity = 1f;
        [Min(0.01f)] public float defaultSize = 1f;
        [Min(0.01f)] public float defaultDuration = 1f;
        [Min(0.01f)] public float defaultPlaybackSpeed = 1f;
    }
}
