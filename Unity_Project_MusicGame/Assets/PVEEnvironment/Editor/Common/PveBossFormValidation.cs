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
    // Batch integration check: run without -quit; this runner exits after restoring editor settings.
    public static class PveBossFormValidation
    {
        private static string[] scenes;
        private static int sceneIndex, phase;
        private static float phaseStart;
        private static double deadline;
        private static bool oldOptionsEnabled, finishing;
        private static EnterPlayModeOptions oldOptions;
        private static int exitCode;
        private static PveBossFormController controller;
        private static Sprite[] normal, damaged;
        private static Button normalButton, damagedButton;
        private static Vector3 position, scale;
        private static readonly string Output = Path.GetFullPath("Logs/BossFormValidation");

        public static void Run()
        {
            try
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled && s.path.Contains("PVEEnvironment/Scenes/"))
                    .Select(s => s.path).ToArray();
                Require(scenes.Length == 4, "Expected four PVE scenes.");
                Directory.CreateDirectory(Output);
                oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
                oldOptions = EditorSettings.enterPlayModeOptions;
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
            catch (Exception exception) { Fail(exception); }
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
                Require(EditorApplication.timeSinceStartup < deadline, "Playback validation timed out.");
                if (!EditorApplication.isPlaying) return;
                if (phase == -1)
                {
                    PveBattleSession.Instance.GetComponent<PveBattleNavigation>().SetDebugPanelOpen(true);
                    phaseStart = Time.realtimeSinceStartup;
                    phase = 0;
                    return;
                }
                if (Time.realtimeSinceStartup - phaseStart < 0.6f) return;
                if (phase == 0)
                {
                    controller = UnityEngine.Object.FindFirstObjectByType<PveBossFormController>();
                    Require(controller != null && !controller.IsDamaged, "Scene must start with normal form.");
                    normal = ReadFrames("normalFrames");
                    damaged = ReadFrames("damagedFrames");
                    var fallbackExpected = scenes[sceneIndex].Contains("BattleBridge");
                    Require(controller.UsesNormalForDamaged == fallbackExpected, "Wrong damaged fallback configuration.");
                    Require(normal.Length == 151 && normal.All(s => s != null), "Invalid normal frames.");
                    if (fallbackExpected) damaged = normal;
                    Require(damaged.Length == 151 && damaged.All(s => s != null), "Invalid damaged frames.");
                    if (!fallbackExpected)
                        Require(damaged.All(s => AssetDatabase.GetAssetPath(s).Contains("/DamagedFrames/")), "Damaged form references normal assets.");
                    normalButton = GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/NormalButton").GetComponent<Button>();
                    damagedButton = GameObject.Find("PVE_BattleSession/BattleNavigation/DebugPanel/DamagedButton").GetComponent<Button>();
                    position = controller.transform.localPosition;
                    scale = controller.transform.localScale;
                    CheckAdvanced(normal);
                    Capture("Normal");
                    phase = 1;
                }
                else if (phase == 1)
                {
                    Click(damagedButton);
                    Require(controller.IsDamaged && normalButton.interactable && !damagedButton.interactable, "Damaged button did not switch form.");
                    Require(controller.GetComponent<SpriteRenderer>().sprite == damaged[0], "Damaged animation did not restart at frame zero.");
                    phase = 2;
                }
                else if (phase == 2)
                {
                    CheckAdvanced(damaged);
                    Capture("Damaged");
                    phase = 3;
                }
                else if (phase == 3)
                {
                    Click(normalButton);
                    Require(!controller.IsDamaged && damagedButton.interactable && !normalButton.interactable, "Normal button did not restore form.");
                    Require(controller.GetComponent<SpriteRenderer>().sprite == normal[0], "Normal animation did not restart at frame zero.");
                    phase = 4;
                }
                else
                {
                    CheckAdvanced(normal);
                    Require(controller.transform.localPosition == position && controller.transform.localScale == scale, "Switch moved or rescaled the Boss.");
                    Debug.Log($"BOSS_FORM_PLAYBACK_PASS: {scenes[sceneIndex]} normal -> damaged -> normal; raycast, clicks, restart, playback and placement verified.");
                    sceneIndex++;
                    if (sceneIndex == scenes.Length)
                    {
                        Debug.Log("ALL_BOSS_FORM_PLAYBACK_PASSED");
                        Finish(0);
                        return;
                    }
                    SceneManager.LoadScene(Path.GetFileNameWithoutExtension(scenes[sceneIndex]));
                    phase = -1;
                }
                phaseStart = Time.realtimeSinceStartup;
            }
            catch (Exception exception) { Fail(exception); }
        }

        private static Sprite[] ReadFrames(string field)
        {
            var property = new SerializedObject(controller).FindProperty(field);
            return Enumerable.Range(0, property.arraySize)
                .Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue as Sprite).ToArray();
        }

        private static void Click(Button button)
        {
            Require(button.interactable, "Button is not correctly wired.");
            Canvas.ForceUpdateCanvases();
            var eventSystem = EventSystem.current;
            Require(eventSystem != null, "No EventSystem.");
            var data = new PointerEventData(eventSystem)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, button.transform.TransformPoint(((RectTransform)button.transform).rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            eventSystem.RaycastAll(data, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button, "UI button cannot be hit by a pointer.");
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        private static void CheckAdvanced(Sprite[] expected)
        {
            var sprite = controller.GetComponent<SpriteRenderer>().sprite;
            Require(sprite != expected[0] && Array.IndexOf(expected, sprite) > 0, "Selected form is not animating.");
        }

        private static void Capture(string form) => ScreenCapture.CaptureScreenshot(
            Path.Combine(Output, Path.GetFileNameWithoutExtension(scenes[sceneIndex]) + "_" + form + ".png"));

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void Fail(Exception exception)
        {
            Debug.LogException(exception);
            Finish(1);
        }

        private static void Finish(int code)
        {
            exitCode = code;
            finishing = true;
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
