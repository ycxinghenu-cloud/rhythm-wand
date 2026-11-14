#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using PveEnvironment.CombatVFX;
using RhythmWand.GameplayVFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    public static class PveCombatVfxValidation
    {
        private static int stage, sceneIndex, exitCode, p1Hits, p2Hits;
        private static float since;
        private static double deadline;
        private static bool finishing, oldEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static string runtimeError;
        public static void Run()
        {
            PveBattleSdfSetup.EnsureResources(); PveCombatVfxSetup.Prepare();
            oldEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene(PveViewModeSetup.ScenePaths[0]);
            stage = -1; sceneIndex = exitCode = 0; finishing = false; runtimeError = null;
            deadline = EditorApplication.timeSinceStartup + 150;
            Application.logMessageReceived += Log;
            EditorApplication.update += Tick; EditorApplication.EnterPlaymode();
        }
        private static void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) runtimeError = message;
        }
        private static void Tick()
        {
            try
            {
                if (finishing)
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                    EditorSettings.enterPlayModeOptionsEnabled = oldEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                    Application.logMessageReceived -= Log; EditorApplication.update -= Tick;
                    if (exitCode == 0) Debug.Log("ALL_COMBAT_VFX_TESTS_PASSED: four scenes, isolated bosses/particles/screens, impact timing, UI selection, pooling, solo/duo, no scoring.");
                    EditorApplication.Exit(exitCode); return;
                }
                Require(runtimeError == null, "Runtime error: " + runtimeError);
                Require(EditorApplication.timeSinceStartup < deadline, "VFX validation timed out.");
                if (!EditorApplication.isPlaying) return;
                if (stage == -1) { stage = 0; since = Time.realtimeSinceStartup; return; }
                float wait = stage == 2 ? 2.8f : stage == 4 ? 4f : .65f;
                if (Time.realtimeSinceStartup - since < wait) return;
                var session = PveBattleSession.Instance;
                if (session == null || session.Loading) return;
                var combat = session.CombatVfx;
                Require(combat != null, "Scene has no VFX controller.");
                var nav = session.GetComponent<PveBattleNavigation>();
                if (!nav.DebugPanelOpen)
                {
                    nav.SetDebugPanelOpen(true); nav.Refresh(); since = Time.realtimeSinceStartup; return;
                }
                var first = combat.GetBossHit("P1"); var second = combat.GetBossHit("P2");
                if (stage == 0)
                {
                    Require(first != second && first.GetComponent<SpriteRenderer>() != second.GetComponent<SpriteRenderer>(), "Boss renderers/state shared.");
                    Require(UnityEngine.Object.FindObjectsByType<PveBattleVfxController>(FindObjectsSortMode.None).Length == 1, "Duplicate scene VFX controller.");
                    nav.SetDebugPanelOpen(true); nav.Refresh();
                    if (nav.DebugPlayerId != "P1") Click("DebugPlayerP1");
                    session.PlayerOneStats.SetValues(123, 4); session.PlayerTwoStats.SetValues(456, 7);
                    p1Hits = first.DeliveredHitCount; p2Hits = second.DeliveredHitCount;
                    Click("VfxBurst_DarkPurple");
                    Require(first.DeliveredHitCount == p1Hits && second.DeliveredHitCount == p2Hits, "Hit fired before projectile arrived.");
                    stage = 1;
                }
                else if (stage == 1)
                {
                    Require(first.DeliveredHitCount == p1Hits + 1 && second.DeliveredHitCount == p2Hits, "P1 bolt affected wrong Boss.");
                    ValidateIsolation(combat);
                    Click("VfxStopAll"); Click("DebugPlayerP2"); Click("DamagedButton");
                    Require(combat.GetBossForm("P2").IsDamaged && !combat.GetBossForm("P1").IsDamaged, "Boss forms are shared.");
                    Click("NormalButton"); Click("VfxFire"); stage = 2;
                }
                else if (stage == 2)
                {
                    Require(second.DeliveredHitCount == p2Hits + 6 && first.DeliveredHitCount == p1Hits + 1, "P2 fire sequence crossed sides or missed hits.");
                    foreach (var particles in second.GetComponentsInChildren<ParticleSystem>()) Require(!particles.isPlaying, "Legacy fire duplicated imported flames.");
                    ValidateIsolation(combat); Click("VfxStopAll");
                    Click("VfxShield"); Click("VfxShieldHit"); Click("VfxHeal"); Click("VfxBurst_White");
                    Click("DebugPlayerP1"); Click("VfxShield"); Click("VfxShieldHit"); Click("VfxHeal"); Click("VfxBurst_Magenta"); Click("VfxBurst_BrightYellow");
                    Require(combat.GetActiveEffectCount("P1") == 4 && combat.GetActiveEffectCount("P2") == 3, "Simultaneous effects were replaced across players.");
                    stage = 3;
                }
                else if (stage == 3)
                {
                    ValidateIsolation(combat);
                    Click("VfxStopPlayer");
                    Require(combat.GetActiveEffectCount("P1") == 0 && combat.GetActiveEffectCount("P2") > 0, "Stop selected canceled opponent effects.");
                    Click("DebugPlayerP2"); Click("VfxFire"); Click("VfxFire");
                    stage = 4;
                }
                else if (stage == 4)
                {
                    // Fire finishes at 0.18 + 0.42 + 2.8 + 0.8 = 4.2 seconds.
                    if (combat.ActiveEffectCount > 0 && Time.realtimeSinceStartup - since < 5.5f) return;
                    Require(combat.ActiveEffectCount == 0, "Expired effects were not returned to the pool.");
                    Click("VfxFire"); Click("ViewModeButton");
                    Require(nav.DebugPlayerId == "P1" && !second.gameObject.activeInHierarchy, "Solo retained P2 Boss/selection.");
                    Require(combat.ActiveEffectCount == 0 && !combat.Play(SpellVfxId.Heal, "P2").IsValid, "Solo permits P2 effects.");
                    Click("VfxFire"); Click("VfxHeal"); Click("VfxShieldHit");
                    stage = 5;
                }
                else if (stage == 5)
                {
                    ValidateIsolation(combat);
                    Click("ViewModeButton");
                    Require(second.gameObject.activeInHierarchy && combat.ActiveEffectCount == 0, "Duo did not restore P2/clear solo effects.");
                    Require(session.PlayerOneStats.Score == 123 && session.PlayerOneStats.Combo == 4 && session.PlayerTwoStats.Score == 456 && session.PlayerTwoStats.Combo == 7, "VFX changed scores.");
                    Debug.Log("COMBAT_VFX_SCENE_PASS: " + session.CurrentSceneId);
                    sceneIndex++;
                    if (sceneIndex == 4) { finishing = true; EditorApplication.ExitPlaymode(); return; }
                    Click("VfxFire"); session.SwitchScene(PveBattleSession.SceneIds[sceneIndex]); stage = 0;
                }
                since = Time.realtimeSinceStartup;
            }
            catch (Exception error)
            {
                Debug.LogException(error); exitCode = 1; finishing = true;
                if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            }
        }
        private static void ValidateIsolation(PveBattleVfxController combat)
        {
            Require(combat.Bridge.TryBuildRequest(SpellVfxId.RuneBeam, 1, out var p1) &&
                combat.Bridge.TryBuildRequest(SpellVfxId.RuneBeam, 2, out _), "Player request missing.");
            combat.Bridge.TryBuildRequest(SpellVfxId.RuneBeam, 2, out var p2);
            Require(p1.targetAnchor != p2.targetAnchor && p1.playerScreenCanvas != p2.playerScreenCanvas, "Players share target/screen canvas.");
            var contexts = new[] { p1, p2 };
            foreach (var request in contexts)
            {
                int other = request.playerId == 1 ? p2.renderLayer : p1.renderLayer;
                Require((request.playerCamera.cullingMask & (1 << request.renderLayer)) != 0 &&
                    (request.playerCamera.cullingMask & (1 << other)) == 0, "Camera sees opponent layer.");
                foreach (var graphic in request.playerScreenCanvas.GetComponentsInChildren<Graphic>())
                    Require(graphic.gameObject.layer == request.renderLayer && !graphic.raycastTarget, "Screen VFX leaks layer or intercepts clicks.");
            }
            foreach (var renderer in combat.GetComponentsInChildren<Renderer>())
            {
                Require(renderer.gameObject.layer == p1.renderLayer || renderer.gameObject.layer == p2.renderLayer, "VFX renderer lacks player isolation: " + renderer.name);
                foreach (var material in renderer.sharedMaterials)
                    Require(material != null && material.shader != null && material.shader.isSupported, "VFX material/shader missing.");
            }
        }
        private static void Click(string name)
        {
            var button = GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/" + name).GetComponent<Button>();
            Require(button.IsInteractable(), "Disabled debug button: " + name);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)) };
            var results = new List<RaycastResult>(); EventSystem.current.RaycastAll(data, results);
            Require(results.Count > 0 && results[0].gameObject.GetComponentInParent<Button>() == button,
                "Debug button obstructed: " + name + " / top=" + (results.Count > 0 ? results[0].gameObject.name : "none") + " / position=" + data.position + " / screen=" + Screen.width + "x" + Screen.height);
            ExecuteEvents.ExecuteHierarchy(results[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
