#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    public static class PveViewModeSetup
    {
        public static readonly string[] ScenePaths =
        {
            "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_ForbiddenForest_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_Chamber_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_BattleBridge_Prototype.unity"
        };

        private static string SceneKey(string path) => path.Contains("ForbiddenForest") ? "ForbiddenForest" :
            path.Contains("BattleBridge") ? "BattleBridge" : path.Contains("Chamber") ? "Chamber" : "GreatHall";

        public static void ConfigureInOpenScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!ScenePaths.Contains(scene.path)) return;
            var key = SceneKey(scene.path);
            var path = $"Assets/PVEEnvironment/Background/SinglePlayer/{key}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException($"Missing single-player background: {path}");
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            var preview = GameObject.Find("PVE_Environment/PreviewOnly");
            var canvas = preview.transform.Find("BossFormControls");
            if (canvas == null) return; // A fresh environment receives controls when its Boss is installed.
            var background = GameObject.Find("PVE_Environment/Background/BG_Arena").GetComponent<SpriteRenderer>();
            var controller = preview.GetComponent<PveViewModeController>();
            // Restore the old split configuration before recording it again;
            // this also handles refreshing the controls while previewing solo.
            if (controller != null) controller.SetSinglePlayer(false);
            else controller = preview.AddComponent<PveViewModeController>();
            // Scene-specific refreshes may have just assigned a new background.
            var splitPath = $"Assets/PVEEnvironment/Background/SPR_PVE_{key}_Base.png";
            var split = AssetDatabase.LoadAssetAtPath<Sprite>(splitPath);
            if (split == null) throw new InvalidOperationException($"Missing split background: {splitPath}");
            var splitScale = Vector3.one;
            var splitSize = split.bounds.size;
            var scale = Mathf.Max(10.8f / splitSize.y, 9.6f / splitSize.x);
            splitScale = new Vector3(scale, scale, 1);
            var old = canvas.Find("ViewModeButton");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var button = PveBossFormSetup.CreateButton(canvas, "ViewModeButton", "2 PLAYERS > 1 PLAYER", Vector2.zero);
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.sizeDelta = new Vector2(300, 48);
            rect.anchoredPosition = new Vector2(-24, -24);
            var label = button.GetComponentInChildren<Text>();
            label.rectTransform.sizeDelta = new Vector2(292, 44);
            label.fontSize = 20;
            var atmosphere = GameObject.Find("PVE_Environment/EnvironmentVFX/AnimatedAtmosphere");
            // Candle/window glints match the old hall photograph only.
            var decorations = atmosphere != null ? new[] { atmosphere } : Array.Empty<GameObject>();
            controller.Configure(preview.transform.Find("Preview_P1Camera").GetComponent<Camera>(),
                preview.transform.Find("Preview_P2Camera").GetComponent<Camera>(), background,
                split, AssetDatabase.LoadAssetAtPath<Sprite>(path), splitScale, decorations, label);
            controller.ConfigureBossPlacement(GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor").transform,
                key == "Chamber" ? new Vector3(0, -0.25f, 0) : Vector3.zero);
            UnityEventTools.AddPersistentListener(button.onClick, controller.ToggleMode);
            EditorUtility.SetDirty(controller);
        }

        [MenuItem("PVE Environment/Common/Install or Refresh Single and Two Player Modes")]
        public static void Install()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var path in ScenePaths)
            {
                var scene = EditorSceneManager.OpenScene(path);
                ConfigureInOpenScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("VIEW_MODES_INSTALLED: four scenes support single and two player views.");
        }
    }
}
#endif
