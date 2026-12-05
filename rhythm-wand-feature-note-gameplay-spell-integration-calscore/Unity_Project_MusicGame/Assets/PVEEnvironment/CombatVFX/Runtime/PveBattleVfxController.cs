using System;
using System.Collections.Generic;
using RhythmWand.GameplayVFX;
using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment.CombatVFX
{
    /// <summary>Scene-owned preview adapter. No scoring, damage or rhythm rules.</summary>
    public sealed class PveBattleVfxController : MonoBehaviour
    {
        private sealed class PlayerRig
        {
            internal GameObject Boss;
            internal SpriteRenderer Renderer;
            internal PveBossHitFeedback Hit;
            internal PveBossFormController Form;
            internal PvePlayerVfxContext Context;
            internal SpellVfxHandle Shield;
        }
        private readonly PlayerRig[] players = new PlayerRig[2];
        private readonly Dictionary<SpellVfxHandle, int> active = new();
        private readonly Dictionary<long, int> requests = new();
        private readonly Vector2?[] castViewports = new Vector2?[2];
        public void SetCastViewport(string playerId, Vector2 point) => castViewports[Index(playerId)] = point;
        public Vector2 BossAttackViewport(string playerId)
        {
            var rig=players[Index(playerId)];
            var point=rig.Context.playerCamera.WorldToViewportPoint(rig.Renderer.bounds.center);
            return new Vector2(point.x,point.y);
        }
        private long nextRequest;
        private PveViewModeController view;
        private SpellVfxDirector director;
        public PveCombatVfxBridge Bridge { get; private set; }
        public int ActiveEffectCount => active.Count;

        public static PveBattleVfxController AttachToScene()
        {
            var environment = GameObject.Find("PVE_Environment");
            if (environment == null) return null;
            var existing = environment.GetComponentInChildren<PveBattleVfxController>();
            if (existing != null) return existing;
            var root = new GameObject("CombatVFX");
            root.transform.SetParent(environment.transform, false);
            var controller = root.AddComponent<PveBattleVfxController>();
            controller.Initialize(environment.transform);
            return controller;
        }

        private void Initialize(Transform environment)
        {
            view = environment.GetComponentInChildren<PveViewModeController>();
            var original = environment.Find("GameplayAnchors/BossAnchor/BossVideoPreview").gameObject;
            // Share frame assets/materials, but use separate renderers, animators and hit state.
            var second = Instantiate(original, original.transform.parent);
            second.name = "BossVideoPreview_P2";
            var contexts = new PvePlayerVfxContext[2];
            for (int i = 0; i < 2; i++)
            {
                int layer = LayerMask.NameToLayer(i == 0 ? "PVE_Player1VFX" : "PVE_Player2VFX");
                if (layer < 0) throw new InvalidOperationException("Missing PVE player layers. Run Prepare Combat VFX.");
                var camera = environment.Find("PreviewOnly/Preview_P" + (i + 1) + "Camera").GetComponent<Camera>();
                var boss = i == 0 ? original : second;
                SetLayer(boss.transform, layer);
                var rigRoot = Child(transform, "Player" + (i + 1) + "VFX");
                var canvasObject = new GameObject("ScreenFX", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasObject.transform.SetParent(rigRoot, false);
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera; canvas.planeDistance = 1; canvas.sortingOrder = 500;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(960, 1080); scaler.matchWidthOrHeight = 1;
                SetLayer(canvasObject.transform, layer);
                var context = new PvePlayerVfxContext {
                    playerId = i + 1, playerCamera = camera, screenFxCanvas = canvas, renderLayer = layer,
                    castOrigin = Child(rigRoot, "CastOrigin"), selfAnchor = Child(rigRoot, "SelfAnchor"),
                    bossTarget = Child(rigRoot, "BossSpellTarget")
                };
                var rig = new PlayerRig { Boss = boss, Renderer = boss.GetComponent<SpriteRenderer>(),
                    Hit = boss.GetComponent<PveBossHitFeedback>(), Form = boss.GetComponent<PveBossFormController>(), Context = context };
                rig.Hit.DetachPreviewLabels(); rig.Form.BindControls(null, null, null);
                players[i] = rig; contexts[i] = context;
            }
            int layer1 = players[0].Context.renderLayer, layer2 = players[1].Context.renderLayer;
            players[0].Context.playerCamera.cullingMask = (players[0].Context.playerCamera.cullingMask | (1 << layer1)) & ~(1 << layer2);
            players[1].Context.playerCamera.cullingMask = (players[1].Context.playerCamera.cullingMask | (1 << layer2)) & ~(1 << layer1);
            director = gameObject.AddComponent<SpellVfxDirector>();
            var definitions = Resources.LoadAll<SpellVfxDefinition>("GameplayVFX/Configs");
            if (definitions.Length != 4) throw new InvalidOperationException("Expected four Gameplay VFX definitions.");
            director.ConfigureDefinitions(definitions);
            Bridge = gameObject.AddComponent<PveCombatVfxBridge>();
            Bridge.Configure(director, contexts);
            director.VfxImpact += OnImpact;
            director.VfxFinished += OnFinished;
            if (view != null) view.ModeChanged += ApplyMode;
            ApplyMode(view != null && view.IsSinglePlayer);
        }

        public PveBossHitFeedback GetBossHit(string playerId) => players[Index(playerId)].Hit;
        public PveBossFormController GetBossForm(string playerId) => players[Index(playerId)].Form;
        public int GetActiveEffectCount(string playerId)
        {
            int index = Index(playerId), count = 0;
            foreach (var item in active) if (item.Value == index) count++;
            return count;
        }
        public bool CanPlay(string playerId) => players[Index(playerId)].Boss.activeInHierarchy &&
            !(PveBattleSession.Instance != null && PveBattleSession.Instance.Loading);

        public SpellVfxHandle Play(SpellVfxId spell, string playerId, BurstDamageTier tier = BurstDamageTier.DarkPurple)
        {
            int index = Index(playerId);
            if (!CanPlay(playerId)) return SpellVfxHandle.Invalid;
            UpdateAnchors();
            if (!Bridge.TryBuildRequest(spell, index + 1, out var request)) return SpellVfxHandle.Invalid;
            // One sustained zone/shield/heal per player; burst bolts may overlap.
            if (spell != SpellVfxId.RuneBeam) StopSpell(index, spell);
            request.burstDamageTier = tier;
            request.requestId = ++nextRequest;
            requests.Add(request.requestId, index);
            var handle = Bridge.Play(request);
            if (handle.IsValid)
            {
                active.Add(handle, index);
                spells.Add(handle, spell);
                if (spell == SpellVfxId.Protego) players[index].Shield = handle;
            }
            else requests.Remove(request.requestId);
            return handle;
        }

        private readonly Dictionary<SpellVfxHandle, SpellVfxId> spells = new();
        private void StopSpell(int index, SpellVfxId spell)
        {
            foreach (var item in new List<KeyValuePair<SpellVfxHandle, int>>(active))
                if (item.Value == index && spells[item.Key] == spell) director.Stop(item.Key, VfxStopMode.Immediate);
            if (spell == SpellVfxId.FireZone) players[index].Hit.StopFeedback();
        }
        public bool PlayShieldHit(string playerId)
        {
            if (!CanPlay(playerId)) return false;
            int index = Index(playerId);
            // Preview convenience: create a shield if its previous instance has expired.
            if (!active.ContainsKey(players[index].Shield)) Play(SpellVfxId.Protego, playerId);
            return Bridge.PlayShieldHit(players[index].Shield, index + 1);
        }
        public void StopPlayer(string playerId)
        {
            int index = Index(playerId);
            foreach (var item in new List<KeyValuePair<SpellVfxHandle, int>>(active))
                if (item.Value == index) director.Stop(item.Key, VfxStopMode.Immediate);
            players[index].Hit.StopFeedback();
        }
        public void StopAll()
        {
            director.StopAll(VfxStopMode.Immediate);
            foreach (var player in players) player.Hit.StopFeedback();
        }
        private void OnImpact(SpellVfxEvent effect)
        {
            if (!requests.TryGetValue(effect.RequestId, out var index)) return;
            if (effect.SpellId == SpellVfxId.RuneBeam) players[index].Hit.PlayNormalAttack();
            else if (effect.SpellId == SpellVfxId.FireZone) players[index].Hit.PlayFireAttack(false);
        }
        private void OnFinished(SpellVfxEvent effect)
        {
            active.Remove(effect.Handle); spells.Remove(effect.Handle); requests.Remove(effect.RequestId);
        }
        private void ApplyMode(bool single)
        {
            StopAll();
            players[1].Boss.SetActive(!single);
            players[1].Context.screenFxCanvas.gameObject.SetActive(!single);
            players[0].Context.screenFxCanvas.GetComponent<CanvasScaler>().referenceResolution =
                new Vector2(single ? 1920 : 960, 1080);
            UpdateAnchors();
        }
        private void LateUpdate() => UpdateAnchors();
        private void UpdateAnchors()
        {
            if (players[0] == null || players[1] == null) return;
            bool single = view != null && view.IsSinglePlayer;
            for (int i = 0; i < 2; i++)
            {
                var rig = players[i];
                var camera = rig.Context.playerCamera;
                float depth = Vector3.Dot(rig.Boss.transform.position - camera.transform.position, camera.transform.forward);
                var origin = castViewports[i] ?? new Vector2(single ? .5f : (i == 0 ? .2f : .8f), .12f);
                rig.Context.castOrigin.position = camera.ViewportToWorldPoint(new Vector3(origin.x, origin.y, depth));
                rig.Context.selfAnchor.position = camera.ViewportToWorldPoint(new Vector3(.5f, .08f, depth));
                rig.Context.bossTarget.position = rig.Renderer.bounds.center - camera.transform.forward * .05f;
            }
        }
        private void OnDestroy()
        {
            if (view != null) view.ModeChanged -= ApplyMode;
            if (director != null) { director.VfxImpact -= OnImpact; director.VfxFinished -= OnFinished; }
        }
        private static int Index(string id) => id switch { "P1" => 0, "P2" => 1,
            _ => throw new ArgumentException("Expected P1 or P2.", nameof(id)) };
        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform; child.SetParent(parent, false); return child;
        }
        private static void SetLayer(Transform target, int layer)
        {
            target.gameObject.layer = layer;
            foreach (Transform child in target) SetLayer(child, layer);
        }
    }
}
