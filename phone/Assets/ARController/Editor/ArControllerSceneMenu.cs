using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using MusicGame.ARController;

namespace MusicGame.ARController.Editor
{
    public static class ArControllerSceneMenu
    {
        [MenuItem("MusicGame/AR Controller/Create Controller Scene")]
        public static void CreateControllerScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var appObject = new GameObject("AR Controller App");
            appObject.AddComponent<ArControllerApp>();
            var directory = "Assets/Scenes";
            if (!AssetDatabase.IsValidFolder(directory))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
            }
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/ARController.unity");
            Selection.activeGameObject = appObject;
            Debug.Log("Created Assets/Scenes/ARController.unity. Select Android as the build target and configure ARCore before building.");
        }
    }
}
