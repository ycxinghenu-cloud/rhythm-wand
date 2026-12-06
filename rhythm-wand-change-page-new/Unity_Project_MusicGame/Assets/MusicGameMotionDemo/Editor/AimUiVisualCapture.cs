#if UNITY_EDITOR
using System.IO;
using System.Reflection;
using MusicGame.MotionDemo.Notes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    [InitializeOnLoad]
    internal static class AimUiVisualCapture
    {
        private const string StageKey = "RhythmWand.AimUiVisualCapture.Stage";
        private static readonly string RequestPath = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "aim-ui-capture.request");
        private static readonly string OutputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "docs", "aim-ui-check.png"));
        private static double stageStartedAt;

        [InitializeOnLoadMethod]
        private static void ResumeAfterReload()
        {
            if (!File.Exists(RequestPath)) return;
            Debug.Log("AIM_UI_VISUAL_CAPTURE: initialize stage=" + SessionState.GetInt(StageKey, 0));
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void Run()
        {
            SessionState.SetInt(StageKey, 0);
            Debug.Log("AIM_UI_VISUAL_CAPTURE: run");
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            int stage = SessionState.GetInt(StageKey, 0);
            if (stage == 0)
            {
                EditorSceneManager.OpenScene("Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity");
                SessionState.SetInt(StageKey, 1);
                Debug.Log("AIM_UI_VISUAL_CAPTURE: entering play mode");
                EditorApplication.EnterPlaymode();
                return;
            }

            if (!EditorApplication.isPlaying) return;
            if (stage == 1)
            {
                var game = Object.FindFirstObjectByType<ShrinkingNoteGame>();
                if (!game) return;
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var integrated = (bool)typeof(ShrinkingNoteGame).GetField("integratedPresentation", flags).GetValue(game);
                if (!integrated) return;
                typeof(ShrinkingNoteGame).GetMethod("OpenAimControls", flags).Invoke(game, null);
                stageStartedAt = EditorApplication.timeSinceStartup;
                SessionState.SetInt(StageKey, 2);
                Debug.Log("AIM_UI_VISUAL_CAPTURE: aim controls opened");
                return;
            }

            if (stage == 2 && EditorApplication.timeSinceStartup - stageStartedAt > 1)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
                ScreenCapture.CaptureScreenshot(OutputPath);
                stageStartedAt = EditorApplication.timeSinceStartup;
                SessionState.SetInt(StageKey, 3);
                Debug.Log("AIM_UI_VISUAL_CAPTURE: screenshot requested");
                return;
            }

            if (stage == 3 && File.Exists(OutputPath) && new FileInfo(OutputPath).Length > 0 && EditorApplication.timeSinceStartup - stageStartedAt > 1)
            {
                Debug.Log("AIM_UI_VISUAL_CAPTURE_PASS: " + OutputPath);
                SessionState.SetInt(StageKey, 4);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }
    }
}
#endif
