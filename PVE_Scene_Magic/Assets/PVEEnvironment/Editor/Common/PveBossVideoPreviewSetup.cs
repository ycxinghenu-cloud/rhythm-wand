#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PveEnvironment.Editor
{
    public static class PveBossVideoPreviewSetup
    {
        private const string DefaultScenePath = "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity";
        private const string ForestScenePath = "Assets/PVEEnvironment/Scenes/PVE_ForbiddenForest_Prototype.unity";
        private const string ChamberScenePath = "Assets/PVEEnvironment/Scenes/PVE_Chamber_Prototype.unity";
        private const string BattleBridgeScenePath = "Assets/PVEEnvironment/Scenes/PVE_BattleBridge_Prototype.unity";
        private const string MinistryAtriumScenePath = "Assets/PVEEnvironment/Scenes/PVE_MinistryAtrium_Prototype.unity";
        private const string FramesFolder = "Assets/PVEEnvironment/BossPreview/Frames";

        private static readonly string[] FormalScenePaths =
        {
            DefaultScenePath,
            ForestScenePath,
            ChamberScenePath,
            BattleBridgeScenePath,
            MinistryAtriumScenePath
        };

        [MenuItem("PVE Environment/Common/Create or Refresh Boss Loop Preview")]
        public static void CreateOrRefreshBossVideoPreview()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var frames = ImportAndLoadFrames();
            if (frames.Length == 0)
            {
                Notify("PVE Boss Preview", "No transparent Boss frames were found.");
                return;
            }

            var activeScenePath = EditorSceneManager.GetActiveScene().path;
            if (Array.IndexOf(FormalScenePaths, activeScenePath) < 0)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(DefaultScenePath);
            }

            CreatePreviewInOpenScene(frames);
            AssetDatabase.SaveAssets();

            Notify(
                "PVE Boss Preview",
                $"Created a transparent {frames.Length}-frame loop at 15 FPS. One loop lasts about {frames.Length / 15f:0.00}s.");
        }

        [MenuItem("PVE Environment/Common/Refresh Boss Preview In All Scenes")]
        public static void RefreshBossPreviewInAllScenes()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var frames = ImportAndLoadFrames();
            if (frames.Length == 0)
            {
                Notify("PVE Boss Preview", "No transparent Boss frames were found.");
                return;
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            foreach (var scenePath in FormalScenePaths)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                {
                    Debug.LogWarning($"PVE Boss Preview: scene was not found at {scenePath}.");
                    continue;
                }

                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                CreatePreviewInOpenScene(frames);
            }

            AssetDatabase.SaveAssets();
            Notify(
                "PVE Boss Preview",
                $"Updated all formal scenes with {frames.Length} transparent frames at 15 FPS. " +
                $"One loop lasts about {frames.Length / 15f:0.00}s.");
        }

        private static void CreatePreviewInOpenScene(Sprite[] frames)
        {
            var bossAnchor = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor");
            if (bossAnchor == null)
            {
                Debug.LogError("PVE Boss Preview: BossAnchor was not found.");
                return;
            }

            var oldPreview = bossAnchor.transform.Find("BossVideoPreview");
            var localPosition = new Vector3(0f, 2.85f, 0f);
            var localScale = new Vector3(0.68f, 0.68f, 1f);
            if (oldPreview != null)
            {
                localPosition = oldPreview.localPosition;
                localScale = oldPreview.localScale;
                UnityEngine.Object.DestroyImmediate(oldPreview.gameObject);
            }

            var preview = new GameObject("BossVideoPreview");
            preview.transform.SetParent(bossAnchor.transform, false);
            preview.transform.localPosition = localPosition;
            preview.transform.localScale = localScale;

            var renderer = preview.AddComponent<SpriteRenderer>();
            renderer.sprite = frames[0];
            renderer.color = Color.white;
            renderer.sortingOrder = 50;

            var animator = preview.AddComponent<PveBossFrameAnimator>();
            animator.Configure(renderer, frames, 15f, true);

            var placeholder = GameObject.Find("PVE_Environment/PreviewOnly/BossSizePlaceholder");
            if (placeholder != null)
                placeholder.SetActive(false);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        private static Sprite[] ImportAndLoadFrames()
        {
            var paths = Directory.GetFiles(FramesFolder, "Boss_*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(paths, StringComparer.Ordinal);
            var result = new List<Sprite>(paths.Length);

            foreach (var filePath in paths)
            {
                var assetPath = filePath.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                    continue;

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 128f;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 1024;
                importer.textureCompression = TextureImporterCompression.Uncompressed;

                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                    result.Add(sprite);
            }

            return result.ToArray();
        }

        private static void Notify(string title, string message)
        {
            if (Application.isBatchMode)
                Debug.Log($"{title}: {message}");
            else
                EditorUtility.DisplayDialog(title, message, "OK");
        }
    }
}
#endif
