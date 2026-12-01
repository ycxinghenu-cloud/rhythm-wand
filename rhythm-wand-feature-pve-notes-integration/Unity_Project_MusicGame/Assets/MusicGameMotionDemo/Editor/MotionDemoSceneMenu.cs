#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MusicGame.MotionDemo;

namespace MusicGame.MotionDemo.Editor
{
    public static class MotionDemoSceneMenu
    {
        private const string ScenePath = "Assets/Scenes/MotionMappingDemo.unity";

        [MenuItem("MusicGame/Motion Demo/Create or Open Demo Scene")]
        public static void CreateOrOpenDemoScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Stop Play Mode before creating or opening the Motion Mapping Demo scene.");
                return;
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("MotionDemo");
            root.AddComponent<MotionDemoBootstrap>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = root;
            Debug.Log($"Motion Mapping Demo scene saved to {ScenePath}. Press Play to run it.");
        }
    }
}
#endif
