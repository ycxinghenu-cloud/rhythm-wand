#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PveEnvironment.Editor
{
    // Builds the second PVE environment while preserving the shared gameplay contract.
    public static class PveForbiddenForestSceneSetup
    {
        public const string SourceScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity";
        public const string ForestScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_ForbiddenForest_Prototype.unity";
        public const string ForestBackgroundPath =
            "Assets/PVEEnvironment/Background/SPR_PVE_ForbiddenForest_Base.png";

        private const string SharedDustMaterialPath =
            "Assets/PVEEnvironment/VFX/Common/Materials/MAT_SoftParticle_Base.mat";
        private const string ForestDustMaterialPath =
            "Assets/PVEEnvironment/VFX/ForbiddenForest/Materials/MAT_ForbiddenForest_Dust.mat";
        private const string ForestFogMaterialPath =
            "Assets/PVEEnvironment/VFX/ForbiddenForest/Materials/MAT_ForbiddenForest_Fog.mat";
        private const string SharedLightingProfilePath =
            "Assets/PVEEnvironment/Lighting/PVE_Environment_VolumeProfile.asset";
        private const string ForestLightingProfilePath =
            "Assets/PVEEnvironment/Lighting/PVE_ForbiddenForest_VolumeProfile.asset";

        private const float HalfScreenWorldHeight = 10.8f;
        // Match the original Forest Boss's visible height and foot position.
        internal static readonly Vector3 ForestBossLocalPosition =
            new(0f, 2.719899f, 0f);
        internal static readonly Vector3 ForestBossLocalScale =
            new(0.466003f, 0.466003f, 1f);

        [MenuItem("PVE Environment/Forbidden Forest/Create or Refresh Scene")]
        public static void CreateOrRefreshForbiddenForestScene()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportForestBackground();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ForestScenePath) == null)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceScenePath) == null)
                {
                    Debug.LogError($"Forbidden Forest setup: source scene was not found at {SourceScenePath}.");
                    return;
                }

                if (!AssetDatabase.CopyAsset(SourceScenePath, ForestScenePath))
                {
                    Debug.LogError("Forbidden Forest setup: failed to duplicate the Great Hall scene.");
                    return;
                }

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene(ForestScenePath);
            var background = GameObject.Find("PVE_Environment/Background/BG_Arena")
                ?.GetComponent<SpriteRenderer>();
            var forestSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ForestBackgroundPath);
            if (background == null || forestSprite == null)
            {
                Debug.LogError("Forbidden Forest setup: BG_Arena or forest Sprite is missing.");
                return;
            }

            background.sprite = forestSprite;
            background.color = Color.white;
            background.sortingOrder = -200;
            // Keep the Boss contract unchanged and reframe only the landscape artwork.
            // The source image's path sits lower than the Great Hall floor, so zoom and
            // raise it until the shared BossAnchor reads as standing on the forest path.
            background.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            background.transform.localRotation = Quaternion.identity;
            background.transform.localScale = new Vector3(1.25f, 1.25f, 1f);

            // Candle flames and window glints belong to the Great Hall only.
            var hallAtmosphere = GameObject.Find(
                "PVE_Environment/EnvironmentVFX/AnimatedAtmosphere");
            if (hallAtmosphere != null)
                Object.DestroyImmediate(hallAtmosphere);

            ConfigureForestDust();
            CreateOrRefreshForestFog();
            ConfigureForestBossPlacement();
            AssignIndependentForestLightingProfile();
            ValidateSharedInterfaces();
            AddScenesToBuildSettings();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ForestScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log(
                "Forbidden Forest scene ready. It keeps the same PVE_Environment interface paths " +
                "and Boss preview as the Great Hall scene.");
        }

        [MenuItem("PVE Environment/Forbidden Forest/Validate Scene")]
        public static void ValidateForbiddenForestScene()
        {
            if (EditorSceneManager.GetActiveScene().path != ForestScenePath)
                EditorSceneManager.OpenScene(ForestScenePath);

            var errors = ValidateSharedInterfaces();
            var background = GameObject.Find("PVE_Environment/Background/BG_Arena")
                ?.GetComponent<SpriteRenderer>();
            var forestSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ForestBackgroundPath);
            if (background == null || background.sprite != forestSprite)
            {
                Debug.LogError("Forbidden Forest validation: BG_Arena is not using the forest background.");
                errors++;
            }

            if (errors == 0)
                Debug.Log("Forbidden Forest validation passed: shared PVE interfaces are intact.");
        }

        [MenuItem("PVE Environment/Forbidden Forest/Capture Preview")]
        public static void CaptureForbiddenForestPreview()
        {
            if (EditorSceneManager.GetActiveScene().path != ForestScenePath)
                EditorSceneManager.OpenScene(ForestScenePath);

            var camera = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera")
                ?.GetComponent<Camera>();
            if (camera == null)
            {
                Debug.LogError("Forbidden Forest preview: P1 preview camera was not found.");
                return;
            }

            var oldRect = camera.rect;
            var oldTarget = camera.targetTexture;
            var target = new RenderTexture(960, 1080, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(960, 1080, TextureFormat.RGBA32, false);
            try
            {
                // Fill the looping particle systems before rendering so the saved preview
                // represents the in-game atmosphere instead of their empty first frame.
                var particles = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
                foreach (var particleSystem in particles)
                    particleSystem.Simulate(12f, true, true, true);

                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
                image.Apply();

                var projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
                var outputPath = Path.Combine(
                    projectRoot ?? ".", "Logs", "PVE_ForbiddenForestPreview.png");
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                File.WriteAllBytes(outputPath, image.EncodeToPNG());
                Debug.Log($"Forbidden Forest preview saved to: {outputPath}");
            }
            finally
            {
                RenderTexture.active = null;
                camera.targetTexture = oldTarget;
                camera.rect = oldRect;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
            }
        }

        private static void ImportForestBackground()
        {
            var importer = AssetImporter.GetAtPath(ForestBackgroundPath) as TextureImporter;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ForestBackgroundPath);
            if (importer == null || texture == null)
            {
                Debug.LogError($"Forbidden Forest setup: background was not found at {ForestBackgroundPath}.");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = texture.height / HalfScreenWorldHeight;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void ConfigureForestDust()
        {
            var dust = GameObject.Find("PVE_Environment/EnvironmentVFX/VFX_AmbientDust")
                ?.GetComponent<ParticleSystem>();
            if (dust == null)
                return;

            var main = dust.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.10f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.32f, 0.72f, 0.57f, 0.22f),
                new Color(0.66f, 0.94f, 0.80f, 0.62f));
            main.maxParticles = 350;

            var emission = dust.emission;
            emission.rateOverTime = 18f;

            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = GetOrCreateForestMaterial(
                    ForestDustMaterialPath,
                    "MAT_ForbiddenForest_Dust",
                    new Color(0.60f, 0.86f, 0.72f, 0.72f));
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.sortingOrder = -50;
            }
        }

        private static void CreateOrRefreshForestFog()
        {
            var environmentVfx = GameObject.Find("PVE_Environment/EnvironmentVFX")?.transform;
            if (environmentVfx == null)
            {
                Debug.LogError("Forbidden Forest setup: EnvironmentVFX was not found.");
                return;
            }

            var oldFog = environmentVfx.Find("VFX_ForestFog");
            if (oldFog != null)
                Object.DestroyImmediate(oldFog.gameObject);

            var fogObject = new GameObject("VFX_ForestFog");
            fogObject.transform.SetParent(environmentVfx, false);
            fogObject.transform.localPosition = new Vector3(0f, -0.9f, 0f);

            var fog = fogObject.AddComponent<ParticleSystem>();
            var main = fog.main;
            main.duration = 20f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(14f, 22f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(5f, 10f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.7f, 1.6f);
            main.startSizeZ = new ParticleSystem.MinMaxCurve(1f, 1f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.40f, 0.60f, 0.58f, 0.40f),
                new Color(0.58f, 0.76f, 0.72f, 0.64f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 50;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = fog.emission;
            emission.rateOverTime = 2.2f;

            var shape = fog.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(10.5f, 2.8f, 0.2f);

            var velocity = fog.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Unity requires X/Y/Z velocity curves to use the same mode. Keep all
            // three as constants and let the Noise module provide organic variation.
            velocity.x = new ParticleSystem.MinMaxCurve(0.035f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.012f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLifetime = fog.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.62f, 0.78f, 0.74f), 0f),
                    new GradientColorKey(new Color(0.42f, 0.62f, 0.60f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.95f, 0.22f),
                    new GradientAlphaKey(0.82f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var noise = fog.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.strength = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            noise.frequency = 0.12f;
            noise.scrollSpeed = 0.035f;

            var renderer = fog.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = GetOrCreateForestMaterial(
                ForestFogMaterialPath,
                "MAT_ForbiddenForest_Fog",
                new Color(0.46f, 0.67f, 0.62f, 0.78f));
            renderer.sortingOrder = -100;
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }

        private static Material GetOrCreateForestMaterial(string path, string name, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SharedDustMaterialPath);
                if (sharedMaterial == null)
                {
                    Debug.LogError($"Forbidden Forest setup: shared particle material is missing at {SharedDustMaterialPath}.");
                    return null;
                }

                material = new Material(sharedMaterial) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void AssignIndependentForestLightingProfile()
        {
            var volume = GameObject.Find("PVE_Environment/PostProcessing/GlobalVolume_PVE")
                ?.GetComponent<Volume>();
            if (volume == null)
            {
                Debug.LogError("Forbidden Forest setup: GlobalVolume_PVE was not found.");
                return;
            }

            var forestProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ForestLightingProfilePath);
            if (forestProfile == null)
            {
                var sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SharedLightingProfilePath);
                if (sharedProfile == null)
                {
                    Debug.LogError($"Forbidden Forest setup: shared volume profile is missing at {SharedLightingProfilePath}.");
                    return;
                }

                forestProfile = Object.Instantiate(sharedProfile);
                forestProfile.name = "PVE_ForbiddenForest_VolumeProfile";
                AssetDatabase.CreateAsset(forestProfile, ForestLightingProfilePath);
            }

            volume.sharedProfile = forestProfile;
        }

        private static int ValidateSharedInterfaces()
        {
            var requiredPaths = new[]
            {
                "PVE_Environment",
                "PVE_Environment/Background/BG_Arena",
                "PVE_Environment/EnvironmentVFX/VFX_AmbientDust",
                "PVE_Environment/EnvironmentVFX/VFX_ForestFog",
                "PVE_Environment/GameplayAnchors/BossAnchor",
                "PVE_Environment/GameplayAnchors/ArenaCenter",
                "PVE_Environment/GameplayAnchors/P1ViewAnchor",
                "PVE_Environment/GameplayAnchors/P2ViewAnchor",
                "PVE_Environment/GameplayAnchors/SharedEnvironmentVFXAnchor",
                "PVE_Environment/PreviewOnly/Preview_P1Camera",
                "PVE_Environment/PreviewOnly/Preview_P2Camera"
            };

            var errors = 0;
            foreach (var path in requiredPaths)
            {
                if (GameObject.Find(path) != null)
                    continue;

                Debug.LogError($"Forbidden Forest validation: required object is missing: {path}");
                errors++;
            }

            var bossAnchor = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor");
            if (bossAnchor != null && bossAnchor.transform.Find("BossVideoPreview") == null)
            {
                Debug.LogWarning(
                    "Forbidden Forest validation: BossAnchor is valid, but the optional demo Boss is absent.");
            }
            else if (bossAnchor != null)
            {
                var bossPreview = bossAnchor.transform.Find("BossVideoPreview");
                if (bossPreview.localPosition != ForestBossLocalPosition ||
                    bossPreview.localScale != ForestBossLocalScale)
                {
                    Debug.LogError(
                        "Forbidden Forest validation: Boss preview is not using the forest-specific placement.");
                    errors++;
                }
            }

            return errors;
        }

        private static void ConfigureForestBossPlacement()
        {
            var bossPreview = GameObject.Find(
                "PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            if (bossPreview == null)
            {
                Debug.LogWarning(
                    "Forbidden Forest setup: optional BossVideoPreview is absent; " +
                    "the forest placement will be applied next time it exists.");
                return;
            }

            bossPreview.transform.localPosition = ForestBossLocalPosition;
            bossPreview.transform.localRotation = Quaternion.identity;
            bossPreview.transform.localScale = ForestBossLocalScale;
        }

        private static void AddScenesToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            AddOrEnableScene(scenes, SourceScenePath);
            AddOrEnableScene(scenes, ForestScenePath);

            foreach (var existing in EditorBuildSettings.scenes)
            {
                if (existing.path == SourceScenePath || existing.path == ForestScenePath)
                    continue;
                scenes.Add(existing);
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void AddOrEnableScene(
            ICollection<EditorBuildSettingsScene> scenes,
            string path)
        {
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            if (sceneAsset == null)
                return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
        }
    }
}
#endif
