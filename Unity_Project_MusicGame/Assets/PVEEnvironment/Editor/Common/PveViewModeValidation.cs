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
    // Run in batch mode without -quit. No screenshots are taken.
    public static class PveViewModeValidation
    {
        private static int sceneIndex, phase, firstFireHit;
        private static float phaseStarted;
        private static double deadline;
        private static bool finishing, previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static int exitCode;
        private static PveViewModeController mode;
        private static PveBossFormController form;
        private static PveBossHitFeedback feedback;
        private static Camera primary, secondary;
        private static SpriteRenderer background;
        private static Button toggle;
        private static Vector3 bossPosition, bossScale, splitScale;
        private static Sprite splitSprite;
        private static readonly float[] Aspects = { 4f / 3, 16f / 9, 21f / 9 };

        public static void Run()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            try
            {
                var enabledScenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                Require(enabledScenes.Length == 4 && PveViewModeSetup.ScenePaths.All(enabledScenes.Contains), "Build settings must contain exactly four PVE scenes.");
                Require(!Directory.GetFiles("Assets/PVEEnvironment", "*Ministry*", SearchOption.AllDirectories).Any(), "Removed scene assets still exist.");
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorSceneManager.OpenScene(PveViewModeSetup.ScenePaths[0]);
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
                    EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                    EditorSettings.enterPlayModeOptions = previousOptions;
                    EditorApplication.update -= Tick;
                    EditorApplication.Exit(exitCode);
                    return;
                }
                Require(EditorApplication.timeSinceStartup < deadline, "View mode tests timed out.");
                if (!EditorApplication.isPlaying) return;
                if (phase == -1) { PveBattleSession.Instance.GetComponent<PveBattleNavigation>().SetDebugPanelOpen(true); Next(0); return; }
                var elapsed = Time.time - phaseStarted;
                if (phase == 0 && elapsed > 0.5f)
                {
                    mode = UnityEngine.Object.FindFirstObjectByType<PveViewModeController>();
                    form = UnityEngine.Object.FindFirstObjectByType<PveBossFormController>();
                    feedback = form.GetComponent<PveBossHitFeedback>();
                    primary = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera").GetComponent<Camera>();
                    secondary = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P2Camera").GetComponent<Camera>();
                    background = GameObject.Find("PVE_Environment/Background/BG_Arena").GetComponent<SpriteRenderer>();
                    toggle = GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/ViewModeButton").GetComponent<Button>();
                    bossPosition = form.transform.localPosition;
                    bossScale = form.transform.localScale;
                    splitScale = background.transform.localScale;
                    splitSprite = background.sprite;
                    CheckSplit();
                    Click(toggle);
                    CheckSingle();
                    Require(Mathf.Abs(primary.WorldToViewportPoint(form.transform.position).x - 0.5f) < 0.001f, "Single Boss is not horizontally centered.");
                    Require(UnityEngine.Object.FindObjectsByType<PveBossFrameAnimator>(FindObjectsSortMode.None).Length == 1, "Unexpected duplicated Boss.");
                    Click(PanelButton("NormalAttackButton"));
                    Require(feedback.IsFlashing, "Normal attack failed in single-player mode.");
                    Next(1);
                }
                else if (phase == 1 && elapsed > 0.3f)
                {
                    PlacementRestored();
                    firstFireHit = feedback.DeliveredHitCount;
                    Click(PanelButton("FireAttackButton"));
                    Require(feedback.IsBurning, "Fire attack failed in single-player mode.");
                    Next(2);
                }
                else if (phase == 2 && elapsed > 0.45f)
                {
                    Click(toggle); CheckSplit();
                    Require(feedback.IsBurning, "Changing mode stopped fire attack.");
                    Click(PanelButton("DamagedButton"));
                    Require(form.IsDamaged, "Damaged form switch failed.");
                    Click(toggle); CheckSingle();
                    Require(form.IsDamaged && feedback.IsBurning, "Mode switch reset Boss state.");
                    Next(3);
                }
                else if (phase == 3 && elapsed > 2.5f)
                {
                    Require(feedback.DeliveredHitCount == firstFireHit + 6 && !feedback.IsBurning, "Fire sequence was disrupted by mode switches.");
                    PlacementRestored();
                    Require(form.IsDamaged && form.GetComponent<PveBossFrameAnimator>().FrameCount == 151, "Mode switch broke damaged animation.");
                    primary.aspect = Aspects[0];
                    Next(4);
                }
                else if (phase >= 4 && phase <= 6 && elapsed > 0.15f)
                {
                    CheckCoverage();
                    if (phase < 6) primary.aspect = Aspects[phase - 3];
                    else primary.ResetAspect();
                    Next(phase + 1);
                }
                else if (phase == 7 && elapsed > 0.15f)
                {
                    CheckCoverage();
                    for (var i = 0; i < 5; i++) { Click(toggle); CheckSplit(); Click(toggle); CheckSingle(); }
                    Click(toggle); CheckSplit();
                    PlacementRestored();
                    Click(PanelButton("NormalButton"));
                    Require(!form.IsDamaged, "Normal form could not be restored.");
                    Debug.Log($"VIEW_MODE_PASS: {PveViewModeSetup.ScenePaths[sceneIndex]} single/split UI, centered Boss, correct backgrounds, 4:3/16:9/21:9 coverage, attack/form continuity, repeated switching and restored placement.");
                    sceneIndex++;
                    if (sceneIndex == PveViewModeSetup.ScenePaths.Length) { Debug.Log("ALL_VIEW_MODE_TESTS_PASSED"); Finish(0); return; }
                    SceneManager.LoadScene(Path.GetFileNameWithoutExtension(PveViewModeSetup.ScenePaths[sceneIndex]));
                    Next(-1);
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private static void CheckSingle()
        {
            Require(mode.IsSinglePlayer && primary.enabled && !secondary.enabled && primary.rect == new Rect(0, 0, 1, 1), "Single camera layout is wrong.");
            Require(background.sprite == mode.SingleBackground && AssetDatabase.GetAssetPath(background.sprite).Contains("/SinglePlayer/"), "Wrong single background.");
            Require(UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.enabled) == 1, "Single mode has multiple active cameras.");
            CheckCoverage();
        }
        private static void CheckSplit()
        {
            Require(!mode.IsSinglePlayer && primary.enabled && secondary.enabled && primary.rect == new Rect(0, 0, 0.5f, 1) && secondary.rect == new Rect(0.5f, 0, 0.5f, 1), "Split camera layout is wrong.");
            Require(background.sprite == splitSprite && background.transform.localScale == splitScale, "Split background was not restored.");
        }
        private static void CheckCoverage()
        {
            var size = background.bounds.size;
            var height = primary.orthographicSize * 2;
            Require(size.y + 0.001f >= height && size.x + 0.001f >= height * primary.aspect, "Single background leaves empty borders.");
            Require(Mathf.Approximately(background.transform.localScale.x, background.transform.localScale.y), "Background was stretched.");
        }
        private static void PlacementRestored()
        {
            Require(!feedback.IsFlashing && form.transform.localPosition == bossPosition && form.transform.localScale == bossScale, "Boss placement changed after switching modes.");
        }
        private static Button PanelButton(string name) => GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/" + name).GetComponent<Button>();
        private static void Click(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Require(button.interactable, "Button is not wired.");
            var data = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, button.transform.TransformPoint(((RectTransform)button.transform).rect.center)), button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button, "Button cannot be clicked.");
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        }
        private static void Next(int value) { phase = value; phaseStarted = Time.time; }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Fail(Exception error) { Debug.LogException(error); Finish(1); }
        private static void Finish(int code)
        {
            finishing = true; exitCode = code;
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            else
            {
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(code);
            }
        }
    }
}
#endif
