using System;
using RhythmWand.GameplayVFX;
using UnityEngine;

namespace PveEnvironment.CombatVFX
{
    [Serializable]
    public sealed class PvePlayerVfxContext
    {
        public int playerId;
        public Camera playerCamera;
        public Transform castOrigin;
        public Transform selfAnchor;
        public Transform bossTarget;
        public Canvas screenFxCanvas;
        public int renderLayer = -1;
    }

    /// <summary>
    /// Thin PVE adapter only. It maps player/Boss anchors into the independent
    /// GameplayVFX request contract and intentionally contains no spell rules,
    /// damage, rhythm judgement, input, or Boss-state logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PveCombatVfxBridge : MonoBehaviour
    {
        [SerializeField] private SpellVfxDirector director;
        [SerializeField] private Transform bossTarget;
        [SerializeField] private PvePlayerVfxContext[] players = Array.Empty<PvePlayerVfxContext>();

        public ISpellVfxService Service => director;
        public Transform BossTarget => bossTarget;

        public void Configure(SpellVfxDirector service, PvePlayerVfxContext[] contexts)
        {
            director = service;
            players = contexts;
            bossTarget = contexts.Length > 0 ? contexts[0].bossTarget : null;
        }

        public bool TryBuildRequest(
            SpellVfxId spellId,
            int playerId,
            out SpellVfxRequest request)
        {
            var player = FindPlayer(playerId);
            if (director == null || player == null || player.castOrigin == null || player.selfAnchor == null)
            {
                request = default;
                return false;
            }

            var attacksBoss = spellId == SpellVfxId.RuneBeam || spellId == SpellVfxId.FireZone;
            var target = attacksBoss ? (player.bossTarget != null ? player.bossTarget : bossTarget) : player.selfAnchor;
            if (target == null)
            {
                request = default;
                return false;
            }

            request = SpellVfxRequest.Create(spellId, player.castOrigin, target);
            request.targetPosition = target.position;
            request.targetNormal = Vector3.up;
            request.playerCamera = player.playerCamera;
            request.playerScreenCanvas = player.screenFxCanvas;
            request.playerId = player.playerId;
            request.renderLayer = player.renderLayer;
            return true;
        }

        public SpellVfxHandle Play(SpellVfxId spellId, int playerId)
        {
            if (!TryBuildRequest(spellId, playerId, out var request))
            {
                Debug.LogWarning($"PVE Combat VFX could not build {spellId} for player {playerId}.", this);
                return SpellVfxHandle.Invalid;
            }

            return director.Play(request);
        }

        public SpellVfxHandle PlayBurst(BurstDamageTier damageTier, int playerId)
        {
            if (!TryBuildRequest(SpellVfxId.RuneBeam, playerId, out var request))
            {
                Debug.LogWarning($"PVE Combat VFX could not build burst damage for player {playerId}.", this);
                return SpellVfxHandle.Invalid;
            }

            request.burstDamageTier = damageTier;
            return director.Play(request);
        }

        public SpellVfxHandle Play(SpellVfxRequest externallyConfiguredRequest)
        {
            return director != null
                ? director.Play(externallyConfiguredRequest)
                : SpellVfxHandle.Invalid;
        }

        public bool PlayShieldHit(SpellVfxHandle handle, int playerId, float strength = 1f)
        {
            var player = FindPlayer(playerId);
            if (director == null || player?.selfAnchor == null) return false;
            var hitPosition = player.selfAnchor.position + new Vector3(0.45f, 0.35f, -0.15f);
            return director.PlayShieldHit(handle, hitPosition, strength);
        }

        public bool Stop(SpellVfxHandle handle, VfxStopMode mode = VfxStopMode.FadeOut)
        {
            return director != null && director.Stop(handle, mode);
        }

        public void StopAll(VfxStopMode mode = VfxStopMode.FadeOut)
        {
            director?.StopAll(mode);
        }

        private PvePlayerVfxContext FindPlayer(int playerId)
        {
            foreach (var player in players)
            {
                if (player != null && player.playerId == playerId) return player;
            }
            return null;
        }
    }
}
