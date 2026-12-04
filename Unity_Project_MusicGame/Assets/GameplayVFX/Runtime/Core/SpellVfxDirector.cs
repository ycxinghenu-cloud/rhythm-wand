using System;
using System.Collections.Generic;
using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    [DisallowMultipleComponent]
    public sealed class SpellVfxDirector : MonoBehaviour, ISpellVfxService
    {
        [SerializeField] private List<SpellVfxDefinition> definitions = new List<SpellVfxDefinition>();

        private readonly Dictionary<int, SpellVfxInstance> active = new Dictionary<int, SpellVfxInstance>();
        private readonly Dictionary<SpellVfxId, Stack<SpellVfxInstance>> pools =
            new Dictionary<SpellVfxId, Stack<SpellVfxInstance>>();
        private readonly Dictionary<SpellVfxId, SpellVfxDefinition> runtimeDefinitions =
            new Dictionary<SpellVfxId, SpellVfxDefinition>();

        private int nextHandle = 1;

        public static SpellVfxDirector Instance { get; private set; }

        public void ConfigureDefinitions(IEnumerable<SpellVfxDefinition> values)
        {
            definitions.Clear();
            definitions.AddRange(values);
        }

        public event Action<SpellVfxEvent> VfxStarted;
        public event Action<SpellVfxEvent> VfxImpact;
        public event Action<SpellVfxEvent> VfxFinished;

        private void Awake()
        {
            if (Instance == null) Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var pair in runtimeDefinitions)
            {
                if (pair.Value != null) Destroy(pair.Value);
            }
            runtimeDefinitions.Clear();
        }

        public SpellVfxHandle Play(SpellVfxRequest request)
        {
            request = request.Normalized();
            var definition = GetDefinition(request.spellId);
            if (definition == null)
            {
                Debug.LogError($"Gameplay VFX has no definition for {request.spellId}.", this);
                return SpellVfxHandle.Invalid;
            }

            var handle = new SpellVfxHandle(NextHandleValue());
            var instance = TakeInstance(request.spellId, definition);
            active.Add(handle.Value, instance);
            instance.gameObject.SetActive(true);
            VfxRuntimeUtility.SetLayerRecursively(instance.gameObject, request.renderLayer);
            instance.InternalPlay(this, handle, request, definition);
            // Some effects create renderers during InternalPlay. Apply the player layer
            // again so those runtime children remain isolated to the correct split camera.
            VfxRuntimeUtility.SetLayerRecursively(instance.gameObject, request.renderLayer);
            VfxStarted?.Invoke(new SpellVfxEvent(handle, request.spellId, request.requestId, instance.transform.position));
            return handle;
        }

        public bool SetIntensity(SpellVfxHandle handle, float intensity)
        {
            if (!TryGet(handle, out var instance)) return false;
            instance.InternalSetIntensity(intensity);
            return true;
        }

        public bool Retarget(SpellVfxHandle handle, Transform newTarget)
        {
            if (!TryGet(handle, out var instance)) return false;
            instance.InternalRetarget(newTarget);
            return true;
        }

        public bool PlayShieldHit(SpellVfxHandle handle, Vector3 worldHitPosition, float strength = 1f)
        {
            if (!TryGet(handle, out var instance) || !(instance is ProtegoVfxInstance shield)) return false;
            shield.PlayHit(worldHitPosition, strength);
            return true;
        }

        public bool Stop(SpellVfxHandle handle, VfxStopMode stopMode = VfxStopMode.FadeOut)
        {
            if (!TryGet(handle, out var instance)) return false;
            instance.InternalStop(stopMode);
            return true;
        }

        public void StopAll(VfxStopMode stopMode = VfxStopMode.Immediate)
        {
            var copy = new List<SpellVfxInstance>(active.Values);
            foreach (var instance in copy) instance.InternalStop(stopMode);
        }

        internal void InternalImpact(SpellVfxInstance instance, Vector3 position)
        {
            if (instance == null) return;
            var request = instance.InternalRequest;
            VfxImpact?.Invoke(new SpellVfxEvent(instance.InternalHandle, request.spellId, request.requestId, position));
        }

        internal void InternalComplete(SpellVfxInstance instance)
        {
            if (instance == null) return;
            var handle = instance.InternalHandle;
            if (!handle.IsValid || !active.Remove(handle.Value)) return;

            var request = instance.InternalRequest;
            VfxFinished?.Invoke(new SpellVfxEvent(handle, request.spellId, request.requestId, instance.transform.position));
            instance.InternalReturnedToPool();
            instance.gameObject.SetActive(false);
            if (!pools.TryGetValue(request.spellId, out var pool))
            {
                pool = new Stack<SpellVfxInstance>();
                pools.Add(request.spellId, pool);
            }
            pool.Push(instance);
        }

        private SpellVfxInstance TakeInstance(SpellVfxId id, SpellVfxDefinition definition)
        {
            if (pools.TryGetValue(id, out var pool) && pool.Count > 0) return pool.Pop();

            GameObject target;
            if (definition.prefab != null)
                target = Instantiate(definition.prefab, transform);
            else
            {
                target = new GameObject($"VFX_{id}");
                target.transform.SetParent(transform, false);
            }

            var instance = target.GetComponent<SpellVfxInstance>() ?? AddDefaultInstance(target, id);
            target.SetActive(false);
            return instance;
        }

        private static SpellVfxInstance AddDefaultInstance(GameObject target, SpellVfxId id)
        {
            switch (id)
            {
                case SpellVfxId.RuneBeam: return target.AddComponent<RuneBeamVfxInstance>();
                case SpellVfxId.FireZone: return target.AddComponent<FireZoneVfxInstance>();
                case SpellVfxId.Protego: return target.AddComponent<ProtegoVfxInstance>();
                case SpellVfxId.Heal: return target.AddComponent<HealVfxInstance>();
                default: throw new ArgumentOutOfRangeException(nameof(id), id, null);
            }
        }

        private SpellVfxDefinition GetDefinition(SpellVfxId id)
        {
            foreach (var definition in definitions)
            {
                if (definition != null && definition.spellId == id) return definition;
            }

            if (runtimeDefinitions.TryGetValue(id, out var fallback)) return fallback;
            fallback = CreateFallbackDefinition(id);
            runtimeDefinitions.Add(id, fallback);
            return fallback;
        }

        private static SpellVfxDefinition CreateFallbackDefinition(SpellVfxId id)
        {
            SpellVfxDefinition result;
            switch (id)
            {
                case SpellVfxId.RuneBeam:
                    result = ScriptableObject.CreateInstance<RuneBeamVfxDefinition>();
                    result.defaultColor = new Color(1f, 0.16f, 0.4f, 1f);
                    break;
                case SpellVfxId.FireZone:
                    result = ScriptableObject.CreateInstance<FireZoneVfxDefinition>();
                    result.defaultColor = new Color(1f, 0.22f, 0.025f, 1f);
                    break;
                case SpellVfxId.Protego:
                    result = ScriptableObject.CreateInstance<ProtegoVfxDefinition>();
                    result.defaultColor = new Color(0.68f, 0.86f, 1f, 1f);
                    break;
                case SpellVfxId.Heal:
                    result = ScriptableObject.CreateInstance<HealVfxDefinition>();
                    result.defaultColor = new Color(0.18f, 1f, 0.38f, 1f);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(id), id, null);
            }
            result.hideFlags = HideFlags.HideAndDontSave;
            result.spellId = id;
            return result;
        }

        private bool TryGet(SpellVfxHandle handle, out SpellVfxInstance instance)
        {
            if (!handle.IsValid)
            {
                instance = null;
                return false;
            }

            return active.TryGetValue(handle.Value, out instance);
        }

        private int NextHandleValue()
        {
            if (nextHandle == int.MaxValue) nextHandle = 1;
            while (active.ContainsKey(nextHandle)) nextHandle++;
            return nextHandle++;
        }

    }
}
