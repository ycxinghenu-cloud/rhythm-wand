#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    // Batch integration test; run without -quit. Does not capture screenshots.
    public static class PveBossHitValidation
    {
        private static string[] scenes;
        private static int sceneIndex, phase, initialHits, flashes;
        private static float phaseStarted;
        private static double deadline;
        private static bool finishing, oldOptionsEnabled, sawParticles, sawShake, wasRed, switched;
        private static int exitCode;
        private static EnterPlayModeOptions oldOptions;
        private static PveBossHitFeedback feedback;
        private static PveBossFormController form;
        private static SpriteRenderer renderer;
        private static ParticleSystem flames;
        private static Button normal, fire, damagedForm, normalForm;
        private static Vector3 restPosition, restScale;
        private static Sprite spriteBefore;

        public static void Run()
        {
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            try
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled && s.path.Contains("PVEEnvironment/Scenes/"))
                    .Select(s => s.path).ToArray();
                Require(scenes.Length == 4, "Expected four scenes.");
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorSceneManager.OpenScene(scenes[0]);
                sceneIndex = 0;
                phase = -1;
                finishing = false;
                deadline = EditorApplication.timeSinceStartup + 180;
                EditorApplication.update += Tick;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error) { Fail(error); }
        }

        private static void Tick()
        {
            try
            {
                if (finishing)
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                    EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                    EditorSettings.enterPlayModeOptions = oldOptions;
                    EditorApplication.update -= Tick;
                    EditorApplication.Exit(exitCode);
                    return;
                }
                Require(EditorApplication.timeSinceStartup < deadline, "Hit validation timed out.");
                if (!EditorApplication.isPlaying) return;
                if (phase == -1) { PveBattleSession.Instance.GetComponent<PveBattleNavigation>().SetDebugPanelOpen(true); Next(0); return; }
                var elapsed = Time.time - phaseStarted;
                if (phase == 0 && elapsed > 0.5f)
                {
                    feedback = UnityEngine.Object.FindFirstObjectByType<PveBossHitFeedback>();
                    Require(feedback != null, "No hit feedback component.");
                    form = feedback.GetComponent<PveBossFormController>();
                    renderer = feedback.GetComponent<SpriteRenderer>();
                    flames = feedback.GetComponentInChildren<ParticleSystem>();
                    Require(renderer.sharedMaterial.shader.name == "PVE/Boss Hit" && !ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader), "Invalid hit shader.");
                    Require(flames != null && !flames.isPlaying, "Fire must start inactive.");
                    Require(!ShaderUtil.ShaderHasError(flames.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader), "Invalid fire shader.");
                    normal = Button("NormalAttackButton"); fire = Button("FireAttackButton");
                    damagedForm = Button("DamagedButton"); normalForm = Button("NormalButton");
                    restPosition = feedback.transform.localPosition;
                    restScale = feedback.transform.localScale;
                    initialHits = feedback.DeliveredHitCount;
                    Click(normal);
                    Require(Red() > 0.5f && feedback.IsFlashing, "Normal attack did not turn Boss red.");
                    Next(1);
                }
                else if (phase == 1 && elapsed > 0.04f)
                {
                    Require(Vector3.Distance(restPosition, feedback.transform.localPosition) > 0.0001f, "Boss did not shake.");
                    Next(2);
                }
                else if (phase == 2 && elapsed > 0.3f)
                {
                    Restored();
                    Require(feedback.DeliveredHitCount == initialHits + 1, "Normal attack must hit once.");
                    Click(damagedForm);
                    Require(form.IsDamaged, "Damaged form switch failed.");
                    initialHits = feedback.DeliveredHitCount;
                    Click(fire);
                    Require(feedback.IsBurning && Red() > 0.5f && flames.isEmitting, "Fire attack did not start.");
                    flashes = 1; wasRed = true; sawParticles = sawShake = switched = false;
                    spriteBefore = renderer.sprite;
                    Next(3);
                }
                else if (phase == 3)
                {
                    var red = Red() > 0.01f;
                    if (red && !wasRed) flashes++;
                    wasRed = red;
                    sawParticles |= flames.particleCount > 0;
                    sawShake |= Vector3.Distance(restPosition, feedback.transform.localPosition) > 0.0001f;
                    if (elapsed > 0.75f && !switched)
                    {
                        Require(renderer.sprite != spriteBefore, "Animation stopped during fire attack.");
                        Click(normalForm);
                        Require(!form.IsDamaged, "Cannot change form during fire attack.");
                        switched = true;
                    }
                    if (elapsed < 2.8f) return;
                    Restored();
                    Require(feedback.DeliveredHitCount == initialHits + 6, "Fire attack must hit six times.");
                    Require(flashes == 6 && sawParticles && sawShake, "Expected six visible flashes, fire particles and shaking.");
                    Require(!feedback.IsBurning && !flames.IsAlive(true), "Fire did not finish cleanly.");
                    // Repeated clicks replace the sequence; a normal hit can also
                    // happen during burning without losing the original position.
                    Click(fire); Click(fire); Click(normal);
                    initialHits = feedback.DeliveredHitCount;
                    Next(4);
                }
                else if (phase == 4 && elapsed > 2.8f)
                {
                    Require(feedback.DeliveredHitCount == initialHits + 5, "Repeated clicks stacked fire timers.");
                    Restored();
                    Click(fire);
                    feedback.enabled = false;
                    Restored();
                    Require(!feedback.IsBurning && !flames.IsAlive(true), "Disabling left fire or flash active.");
                    feedback.enabled = true;
                    Click(normal);
                    Require(Red() > 0.5f, "Feedback failed after re-enabling.");
                    Next(5);
                }
                else if (phase == 5 && elapsed > 0.3f)
                {
                    Restored();
                    Debug.Log($"BOSS_HIT_PASS: {scenes[sceneIndex]} UI raycast/clicks; normal flash/shake; six fire pulses/particles; form switch; repeated clicks; disable cleanup.");
                    sceneIndex++;
                    if (sceneIndex == scenes.Length) { Debug.Log("ALL_BOSS_HIT_TESTS_PASSED"); Finish(0); return; }
                    SceneManager.LoadScene(Path.GetFileNameWithoutExtension(scenes[sceneIndex]));
                    Next(-1);
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private static void Next(int next) { phase = next; phaseStarted = Time.time; }
        private static Button Button(string name) => GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/" + name).GetComponent<Button>();
        private static float Red()
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetFloat("_HitAmount");
        }
        private static void Restored()
        {
            Require(!feedback.IsFlashing && Red() == 0, "Red mask was not cleared.");
            Require(feedback.transform.localPosition == restPosition && feedback.transform.localScale == restScale, "Boss placement drifted.");
        }
        private static void Click(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Require(button.interactable, "Button incorrectly wired.");
            var data = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, button.transform.TransformPoint(((RectTransform)button.transform).rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button, "Button blocked from pointer clicks.");
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Fail(Exception error) { Debug.LogException(error); Finish(1); }
        private static void Finish(int code)
        {
            exitCode = code; finishing = true;
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            else
            {
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                EditorApplication.Exit(code);
            }
        }
    }
}
#endif
