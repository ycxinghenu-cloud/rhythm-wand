using System;
using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    public enum SpellVfxId
    {
        RuneBeam = 0,
        FireZone = 1,
        Protego = 2,
        Heal = 3
    }

    public enum BurstDamageTier
    {
        DarkPurple = 0,
        Magenta = 1,
        BrightYellow = 2,
        White = 3
    }

    public enum VfxStopMode
    {
        Immediate = 0,
        FadeOut = 1
    }

    [Serializable]
    public struct SpellVfxRequest
    {
        public SpellVfxId spellId;
        public Transform sourceAnchor;
        public Transform targetAnchor;
        public Vector3 targetPosition;
        public Vector3 targetNormal;
        public Camera playerCamera;
        public Canvas playerScreenCanvas;
        public float intensity;
        public float durationScale;
        public float sizeScale;
        public float playbackSpeed;
        public bool overrideColor;
        public Color color;
        public BurstDamageTier burstDamageTier;
        public int playerId;
        public int renderLayer;
        public long requestId;

        public static SpellVfxRequest Create(SpellVfxId id, Transform source, Transform target = null)
        {
            return new SpellVfxRequest
            {
                spellId = id,
                sourceAnchor = source,
                targetAnchor = target,
                targetPosition = target != null ? target.position : Vector3.zero,
                targetNormal = Vector3.up,
                intensity = 1f,
                durationScale = 1f,
                sizeScale = 1f,
                playbackSpeed = 1f,
                color = Color.white,
                burstDamageTier = BurstDamageTier.DarkPurple,
                renderLayer = -1
            };
        }

        internal SpellVfxRequest Normalized()
        {
            var value = this;
            value.intensity = value.intensity > 0f ? value.intensity : 1f;
            value.durationScale = value.durationScale > 0f ? value.durationScale : 1f;
            value.sizeScale = value.sizeScale > 0f ? value.sizeScale : 1f;
            value.playbackSpeed = value.playbackSpeed > 0f ? value.playbackSpeed : 1f;
            value.targetNormal = value.targetNormal.sqrMagnitude > 0.001f
                ? value.targetNormal.normalized
                : Vector3.up;
            return value;
        }
    }

    public readonly struct SpellVfxHandle : IEquatable<SpellVfxHandle>
    {
        public static readonly SpellVfxHandle Invalid = new SpellVfxHandle(0);

        internal SpellVfxHandle(int value)
        {
            Value = value;
        }

        internal int Value { get; }
        public bool IsValid => Value != 0;

        public bool Equals(SpellVfxHandle other) => Value == other.Value;
        public override bool Equals(object obj) => obj is SpellVfxHandle other && Equals(other);
        public override int GetHashCode() => Value;
        public static bool operator ==(SpellVfxHandle left, SpellVfxHandle right) => left.Equals(right);
        public static bool operator !=(SpellVfxHandle left, SpellVfxHandle right) => !left.Equals(right);
    }

    public readonly struct SpellVfxEvent
    {
        public SpellVfxEvent(SpellVfxHandle handle, SpellVfxId spellId, long requestId, Vector3 position)
        {
            Handle = handle;
            SpellId = spellId;
            RequestId = requestId;
            Position = position;
        }

        public SpellVfxHandle Handle { get; }
        public SpellVfxId SpellId { get; }
        public long RequestId { get; }
        public Vector3 Position { get; }
    }

    public interface ISpellVfxService
    {
        event Action<SpellVfxEvent> VfxStarted;
        event Action<SpellVfxEvent> VfxImpact;
        event Action<SpellVfxEvent> VfxFinished;

        SpellVfxHandle Play(SpellVfxRequest request);
        bool SetIntensity(SpellVfxHandle handle, float intensity);
        bool Retarget(SpellVfxHandle handle, Transform newTarget);
        bool PlayShieldHit(SpellVfxHandle handle, Vector3 worldHitPosition, float strength = 1f);
        bool Stop(SpellVfxHandle handle, VfxStopMode stopMode = VfxStopMode.FadeOut);
    }
}
