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
        private const string TomRiddleFramesFolder = "Assets/PVEEnvironment/BossPreview/TomRiddle/Frames";
        private const string SnakeFramesFolder = "Assets/PVEEnvironment/BossPreview/Snake/Frames";
        private const string TrollFramesFolder = "Assets/PVEEnvironment/BossPreview/Troll/Frames";
        private const string DementorFramesFolder = "Assets/PVEEnvironment/BossPreview/Dementor/Frames";

        private static string GetFramesFolder(string scenePath) => scenePath switch
        {
            ChamberScenePath => SnakeFramesFolder,
            ForestScenePath => TrollFramesFolder,
            BattleBridgeScenePath => DementorFramesFolder,
            _ => TomRiddleFramesFolder
        };

        private static string GetFramePrefix(string scenePath) => scenePath switch
        {
            ChamberScenePath => "Snake",
            ForestScenePath => "Troll",
            BattleBridgeScenePath => "Dementor",
            _ => "TomRiddle"
        };

        private static readonly string[] FormalScenePaths =
        {
            DefaultScenePath,
            ForestScenePath,
            ChamberScenePath,
            BattleBridgeScenePath
        };

        [MenuItem("PVE Environment/Common/Create or Refresh Boss Loop Preview")]
        public static void CreateOrRefreshBossVideoPreview()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var activeScenePath = EditorSceneManager.GetActiveScene().path;
            if (Array.IndexOf(FormalScenePaths, activeScenePath) < 0)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(DefaultScenePath);
            }

            var frames = ImportAndLoadFrames(EditorSceneManager.GetActiveScene().path);
            if (frames.Length == 0)
            {
                Notify("PVE Boss Preview", "No transparent Boss frames were found for this scene.");
                return;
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
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var frameCache = new Dictionary<string, Sprite[]>();
            foreach (var scenePath in FormalScenePaths)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                {
                    Debug.LogWarning($"PVE Boss Preview: scene was not found at {scenePath}.");
                    continue;
                }

                var folder = GetFramesFolder(scenePath);
                if (!frameCache.TryGetValue(folder, out var frames))
                {
                    frames = ImportAndLoadFrames(scenePath);
                    frameCache.Add(folder, frames);
                }
                if (frames.Length == 0)
                {
                    Debug.LogError($"PVE Boss Preview: no frames for {scenePath}; scene left untouched.");
                    continue;
                }
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                CreatePreviewInOpenScene(frames);
            }

            AssetDatabase.SaveAssets();
            Notify(
                "PVE Boss Preview",
                "Refreshed scene-specific Boss animations at 15 FPS. Chamber uses Snake, Forbidden Forest uses Troll, Battle Bridge uses Dementor, and other scenes use Tom Riddle.");
        }

        [MenuItem("PVE Environment/Chamber/Create or Refresh Snake Boss")]
        public static void CreateOrRefreshChamberSnakePreview()
        {
            CreateOrRefreshSceneBoss(ChamberScenePath);
        }

        [MenuItem("PVE Environment/Forbidden Forest/Create or Refresh Troll Boss")]
        public static void CreateOrRefreshForestTrollPreview()
        {
            CreateOrRefreshSceneBoss(ForestScenePath);
        }

        [MenuItem("PVE Environment/Battle Bridge/Create or Refresh Dementor Boss")]
        public static void CreateOrRefreshBattleBridgeDementorPreview()
        {
            CreateOrRefreshSceneBoss(BattleBridgeScenePath);
        }

        private static void CreateOrRefreshSceneBoss(string scenePath)
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var frames = ImportAndLoadFrames(scenePath);
            if (frames.Length == 0)
                throw new InvalidOperationException($"{GetFramePrefix(scenePath)} frames are missing. Run Tools/extract_snake_boss.py with the appropriate --boss option first.");
            if (EditorSceneManager.GetActiveScene().path != scenePath)
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            CreatePreviewInOpenScene(frames);
            AssetDatabase.SaveAssets();
            Debug.Log($"{GetFramePrefix(scenePath)} ready: {frames.Length} transparent frames at 15 FPS.");
        }

        // Batch entry point: import, save, validate serialized references, then render the actual scene.
        public static void InstallAndValidateChamberSnake()
        {
            CreateOrRefreshChamberSnakePreview();
            ApplyDefaultBossPlacement();
            PveChamberSceneSetup.ValidateScene();
            ValidateBossFrames(ChamberScenePath);
            PveChamberSceneSetup.CapturePreview();
            Debug.Log("CHAMBER_SNAKE_VALIDATED: imported frames, playback settings, scene interfaces and render verified.");
        }

        public static void InstallAndValidateSceneBosses()
        {
            InstallAndValidateChamberSnake();
            CreateOrRefreshForestTrollPreview();
            ApplyDefaultBossPlacement();
            PveForbiddenForestSceneSetup.ValidateForbiddenForestScene();
            ValidateBossFrames(ForestScenePath);
            PveForbiddenForestSceneSetup.CaptureForbiddenForestPreview();
            Debug.Log("FOREST_TROLL_VALIDATED: imported frames, playback settings, scene interfaces and render verified.");
        }

        public static void InstallAndValidateBattleBridgeDementor()
        {
            CreateOrRefreshBattleBridgeDementorPreview();
            ApplyDefaultBossPlacement();
            PveBattleBridgeSceneSetup.ValidateScene();
            ValidateBossFrames(BattleBridgeScenePath);
            PveBattleBridgeSceneSetup.CapturePreview();
            Debug.Log("BATTLE_BRIDGE_DEMENTOR_VALIDATED: imported frames, playback settings, scene interfaces and render verified.");
        }

        private static void ApplyDefaultBossPlacement()
        {
            var preview = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            if (preview == null)
                throw new InvalidOperationException("Boss preview is missing.");
            GetDefaultPlacement(EditorSceneManager.GetActiveScene().path, out var position, out var scale);
            preview.transform.localPosition = position;
            preview.transform.localScale = scale;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        public static void ValidateAllSceneBossReferences()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var scenePath in FormalScenePaths)
            {
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                ValidateBossFrames(scenePath);
                var renderer = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview")
                    .GetComponent<SpriteRenderer>();
                if (renderer.sprite == null || !AssetDatabase.GetAssetPath(renderer.sprite)
                    .StartsWith(GetFramesFolder(scenePath) + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Boss display sprite is invalid in {scenePath}.");
                Debug.Log($"Boss references valid: {scenePath} -> {GetFramePrefix(scenePath)}");
            }
            Debug.Log("SCENE_BOSS_REFERENCES_VALIDATED: all four scenes resolve their display sprites and 151 animation frames.");
        }

        private static void ValidateBossFrames(string scenePath)
        {
            var preview = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            var animator = preview != null ? preview.GetComponent<PveBossFrameAnimator>() : null;
            if (animator == null)
                throw new InvalidOperationException("Boss animator is missing.");
            var serialized = new SerializedObject(animator);
            var frames = serialized.FindProperty("frames");
            if (frames.arraySize != 151 || serialized.FindProperty("framesPerSecond").floatValue != 15f ||
                !serialized.FindProperty("loop").boolValue)
                throw new InvalidOperationException("Boss must have 151 frames, 15 FPS and looping enabled.");
            for (var i = 0; i < frames.arraySize; i++)
            {
                var sprite = frames.GetArrayElementAtIndex(i).objectReferenceValue as Sprite;
                if (sprite == null || AssetDatabase.GetAssetPath(sprite) != $"{GetFramesFolder(scenePath)}/{GetFramePrefix(scenePath)}_{i:000}.png")
                    throw new InvalidOperationException($"Boss frame {i} is missing or out of order.");
            }
            if (preview.GetComponent<SpriteRenderer>().sortingOrder != 50)
                throw new InvalidOperationException("Boss must render in the Boss sorting range.");
        }

        private static void GetDefaultPlacement(string scenePath, out Vector3 position, out Vector3 scale)
        {
            position = new Vector3(0f, 2.85f, 0f);
            scale = new Vector3(0.68f, 0.68f, 1f);
            if (scenePath == ChamberScenePath)
            {
                position = PveChamberSceneSetup.SnakeBossLocalPosition;
                scale = PveChamberSceneSetup.SnakeBossLocalScale;
            }
            else if (scenePath == ForestScenePath)
            {
                position = PveForbiddenForestSceneSetup.ForestBossLocalPosition;
                scale = PveForbiddenForestSceneSetup.ForestBossLocalScale;
            }
            else if (scenePath == BattleBridgeScenePath)
            {
                position = PveBattleBridgeSceneSetup.DementorBossLocalPosition;
                scale = PveBattleBridgeSceneSetup.DementorBossLocalScale;
            }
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
            var scenePath = EditorSceneManager.GetActiveScene().path;
            GetDefaultPlacement(scenePath, out var localPosition, out var localScale);
            if (oldPreview != null)
            {
                var oldRenderer = oldPreview.GetComponent<SpriteRenderer>();
                var sameBoss = oldRenderer != null && oldRenderer.sprite != null &&
                    AssetDatabase.GetAssetPath(oldRenderer.sprite).StartsWith(
                        Path.GetDirectoryName(GetFramesFolder(scenePath)).Replace('\\', '/') + "/", StringComparison.Ordinal);
                if (sameBoss)
                {
                    localPosition = oldPreview.localPosition;
                    localScale = oldPreview.localScale;
                }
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
            PveBossFormSetup.ConfigureInOpenScene(preview, frames, GetFramePrefix(scenePath));

            var placeholder = GameObject.Find("PVE_Environment/PreviewOnly/BossSizePlaceholder");
            if (placeholder != null)
                placeholder.SetActive(false);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        }

        private static Sprite[] ImportAndLoadFrames(string scenePath)
        {
            return ImportFrameFolder(GetFramesFolder(scenePath), GetFramePrefix(scenePath) + "_*.png");
        }

        internal static Sprite[] ImportFrameFolder(string folder, string pattern)
        {
            if (!Directory.Exists(folder))
                return Array.Empty<Sprite>();
            var paths = Directory.GetFiles(folder, pattern, SearchOption.TopDirectoryOnly);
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
