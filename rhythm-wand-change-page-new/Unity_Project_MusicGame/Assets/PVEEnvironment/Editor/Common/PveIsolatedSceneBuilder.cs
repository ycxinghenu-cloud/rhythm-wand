#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PveEnvironment.Editor
{
    internal sealed class PveIsolatedSceneConfig
    {
        public string DisplayName;
        public string ScenePath;
        public string BackgroundPath;
        public string DustMaterialPath;
        public string MistMaterialPath;
        public string VolumeProfilePath;
        public string MistObjectName;
        public bool EnableMist = true;
        public string PreviewFileName;
        public Color DustMaterialColor;
        public Color DustColorMin;
        public Color DustColorMax;
        public Color MistMaterialColor;
        public Color MistColorMin;
        public Color MistColorMax;
        public float DustEmission;
        public float MistEmission;
        public float MistVelocityX;
        public float MistVelocityY;
        public Vector3 BossLocalPosition;
        public Vector3 BossLocalScale;
    }

    /// <summary>
    /// Shared mechanics for isolated PVE environment scenes. Scene-specific values
    /// live in one dedicated menu class per environment and never target another scene.
    /// </summary>
    internal static class PveIsolatedSceneBuilder
    {
        private const string SourceScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity";
        private const string SharedDustMaterialPath =
            "Assets/PVEEnvironment/VFX/Common/Materials/MAT_SoftParticle_Base.mat";
        private const string SharedVolumeProfilePath =
            "Assets/PVEEnvironment/Lighting/PVE_Environment_VolumeProfile.asset";
        private const float HalfScreenWorldWidth = 9.6f;
        private const float HalfScreenWorldHeight = 10.8f;

        public static void CreateOrRefresh(PveIsolatedSceneConfig config)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ImportBackground(config);

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(config.ScenePath) == null)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SourceScenePath) == null)
                {
                    Debug.LogError($"{config.DisplayName}: source scene is missing at {SourceScenePath}.");
                    return;
                }

                if (!AssetDatabase.CopyAsset(SourceScenePath, config.ScenePath))
                {
                    Debug.LogError($"{config.DisplayName}: could not create the isolated scene.");
                    return;
                }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.OpenScene(config.ScenePath, OpenSceneMode.Single);
            var background = GameObject.Find("PVE_Environment/Background/BG_Arena")
                ?.GetComponent<SpriteRenderer>();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(config.BackgroundPath);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(config.BackgroundPath);
            if (background == null || sprite == null || texture == null)
            {
                Debug.LogError($"{config.DisplayName}: BG_Arena or its formal background is missing.");
                return;
            }

            background.sprite = sprite;
            background.color = Color.white;
            background.sortingOrder = -200;
            background.transform.localPosition = Vector3.zero;
            background.transform.localRotation = Quaternion.identity;

            var ppu = texture.height / HalfScreenWorldHeight;
            var sourceWorldWidth = texture.width / ppu;
            var coverScale = Mathf.Max(1f, HalfScreenWorldWidth / sourceWorldWidth);
            background.transform.localScale = new Vector3(coverScale, coverScale, 1f);

            // Great Hall candles and stained-glass stars are not shared environment code.
            var hallAtmosphere = GameObject.Find(
                "PVE_Environment/EnvironmentVFX/AnimatedAtmosphere");
            if (hallAtmosphere != null)
                Object.DestroyImmediate(hallAtmosphere);

            ConfigureDust(config);
            if (config.EnableMist)
                CreateOrRefreshMist(config);
            else
                RemoveDisabledMist(config);
            ConfigureBossPlacement(config);
            AssignIndependentVolumeProfile(config);
            AddSceneToBuildSettings(config.ScenePath);
            PveViewModeSetup.ConfigureInOpenScene();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, config.ScenePath);
            AssetDatabase.SaveAssets();

            var errors = ValidateOpenScene(config);
            if (errors == 0)
                Debug.Log($"{config.DisplayName} scene ready: isolated assets and shared gameplay interfaces validated.");
        }

        public static void Validate(PveIsolatedSceneConfig config)
        {
            if (EditorSceneManager.GetActiveScene().path != config.ScenePath)
                EditorSceneManager.OpenScene(config.ScenePath, OpenSceneMode.Single);

            var errors = ValidateOpenScene(config);
            if (errors == 0)
                Debug.Log($"{config.DisplayName} validation passed.");
        }

        public static void CapturePreview(PveIsolatedSceneConfig config)
        {
            if (EditorSceneManager.GetActiveScene().path != config.ScenePath)
                EditorSceneManager.OpenScene(config.ScenePath, OpenSceneMode.Single);

            var camera = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera")
                ?.GetComponent<Camera>();
            if (camera == null)
            {
                Debug.LogError($"{config.DisplayName}: P1 preview camera is missing.");
                return;
            }

            foreach (var particleSystem in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
                particleSystem.Simulate(12f, true, true, true);

            var oldRect = camera.rect;
            var oldTarget = camera.targetTexture;
            var target = new RenderTexture(960, 1080, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(960, 1080, TextureFormat.RGBA32, false);
            try
            {
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0f, 0f, target.width, target.height), 0, 0);
                image.Apply();

                var projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? ".";
                var outputPath = Path.Combine(projectRoot, "Logs", config.PreviewFileName);
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                File.WriteAllBytes(outputPath, image.EncodeToPNG());
                Debug.Log($"{config.DisplayName} preview saved to: {outputPath}");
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

        private static void ImportBackground(PveIsolatedSceneConfig config)
        {
            var importer = AssetImporter.GetAtPath(config.BackgroundPath) as TextureImporter;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(config.BackgroundPath);
            if (importer == null || texture == null)
            {
                Debug.LogError($"{config.DisplayName}: background is missing at {config.BackgroundPath}.");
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

        private static void ConfigureDust(PveIsolatedSceneConfig config)
        {
            var dust = GameObject.Find("PVE_Environment/EnvironmentVFX/VFX_AmbientDust")
                ?.GetComponent<ParticleSystem>();
            if (dust == null)
            {
                Debug.LogError($"{config.DisplayName}: shared VFX_AmbientDust object is missing.");
                return;
            }

            var main = dust.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.035f, 0.11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.10f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                config.DustColorMin, config.DustColorMax);
            main.maxParticles = 350;

            var emission = dust.emission;
            emission.rateOverTime = config.DustEmission;

            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetOrCreateMaterial(
                config.DustMaterialPath,
                Path.GetFileNameWithoutExtension(config.DustMaterialPath),
                config.DustMaterialColor);
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortingOrder = -50;
        }

        private static void CreateOrRefreshMist(PveIsolatedSceneConfig config)
        {
            var environmentVfx = GameObject.Find("PVE_Environment/EnvironmentVFX")?.transform;
            if (environmentVfx == null)
            {
                Debug.LogError($"{config.DisplayName}: EnvironmentVFX is missing.");
                return;
            }

            var oldMist = environmentVfx.Find(config.MistObjectName);
            if (oldMist != null)
                Object.DestroyImmediate(oldMist.gameObject);

            var mistObject = new GameObject(config.MistObjectName);
            mistObject.transform.SetParent(environmentVfx, false);
            mistObject.transform.localPosition = new Vector3(0f, -0.9f, 0f);

            var mist = mistObject.AddComponent<ParticleSystem>();
            var main = mist.main;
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
                config.MistColorMin, config.MistColorMax);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 42;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = mist.emission;
            emission.rateOverTime = config.MistEmission;

            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(10.5f, 3.2f, 0.2f);

            var velocity = mist.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Keep all axes in Constant mode to satisfy Unity's particle requirement.
            velocity.x = new ParticleSystem.MinMaxCurve(config.MistVelocityX);
            velocity.y = new ParticleSystem.MinMaxCurve(config.MistVelocityY);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLifetime = mist.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.22f),
                    new GradientAlphaKey(0.78f, 0.72f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var noise = mist.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.strength = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            noise.frequency = 0.12f;
            noise.scrollSpeed = 0.035f;

            var renderer = mist.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = GetOrCreateMaterial(
                config.MistMaterialPath,
                Path.GetFileNameWithoutExtension(config.MistMaterialPath),
                config.MistMaterialColor);
            renderer.sortingOrder = -100;
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }

        private static void RemoveDisabledMist(PveIsolatedSceneConfig config)
        {
            var disabledMist = GameObject.Find(
                $"PVE_Environment/EnvironmentVFX/{config.MistObjectName}");
            if (disabledMist != null)
                Object.DestroyImmediate(disabledMist);
        }

        private static Material GetOrCreateMaterial(string path, string name, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SharedDustMaterialPath);
                if (sharedMaterial == null)
                {
                    Debug.LogError($"Shared particle material is missing at {SharedDustMaterialPath}.");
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

        private static void AssignIndependentVolumeProfile(PveIsolatedSceneConfig config)
        {
            var volume = GameObject.Find("PVE_Environment/PostProcessing/GlobalVolume_PVE")
                ?.GetComponent<Volume>();
            if (volume == null)
            {
                Debug.LogError($"{config.DisplayName}: GlobalVolume_PVE is missing.");
                return;
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(config.VolumeProfilePath);
            if (profile == null)
            {
                var sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SharedVolumeProfilePath);
                if (sharedProfile == null)
                {
                    Debug.LogError($"Shared Volume Profile is missing at {SharedVolumeProfilePath}.");
                    return;
                }

                profile = Object.Instantiate(sharedProfile);
                profile.name = Path.GetFileNameWithoutExtension(config.VolumeProfilePath);
                AssetDatabase.CreateAsset(profile, config.VolumeProfilePath);
            }

            volume.sharedProfile = profile;
        }

        private static void ConfigureBossPlacement(PveIsolatedSceneConfig config)
        {
            var bossPreview = GameObject.Find(
                "PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            if (bossPreview == null)
            {
                Debug.LogWarning(
                    $"{config.DisplayName}: optional BossVideoPreview is absent; " +
                    "the scene-specific placement will be applied next time the preview exists.");
                return;
            }

            bossPreview.transform.localPosition = config.BossLocalPosition;
            bossPreview.transform.localRotation = Quaternion.identity;
            bossPreview.transform.localScale = config.BossLocalScale;
        }

        private static int ValidateOpenScene(PveIsolatedSceneConfig config)
        {
            var requiredPaths = new List<string>
            {
                "PVE_Environment",
                "PVE_Environment/Background/BG_Arena",
                "PVE_Environment/EnvironmentVFX/VFX_AmbientDust",
                "PVE_Environment/GameplayAnchors/BossAnchor",
                "PVE_Environment/GameplayAnchors/ArenaCenter",
                "PVE_Environment/GameplayAnchors/P1ViewAnchor",
                "PVE_Environment/GameplayAnchors/P2ViewAnchor",
                "PVE_Environment/GameplayAnchors/SharedEnvironmentVFXAnchor",
                "PVE_Environment/PreviewOnly/Preview_P1Camera",
                "PVE_Environment/PreviewOnly/Preview_P2Camera"
            };
            if (config.EnableMist)
                requiredPaths.Add($"PVE_Environment/EnvironmentVFX/{config.MistObjectName}");

            var errors = 0;
            foreach (var path in requiredPaths)
            {
                if (GameObject.Find(path) != null)
                    continue;
                Debug.LogError($"{config.DisplayName}: required object is missing: {path}");
                errors++;
            }

            var background = GameObject.Find("PVE_Environment/Background/BG_Arena")
                ?.GetComponent<SpriteRenderer>();
            var expectedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(config.BackgroundPath);
            var viewMode = Object.FindFirstObjectByType<PveViewModeController>();
            if (viewMode != null && viewMode.IsSinglePlayer) expectedSprite = viewMode.SingleBackground;
            if (background == null || background.sprite != expectedSprite)
            {
                Debug.LogError($"{config.DisplayName}: BG_Arena is not using its isolated background.");
                errors++;
            }

            var volume = GameObject.Find("PVE_Environment/PostProcessing/GlobalVolume_PVE")
                ?.GetComponent<Volume>();
            if (volume == null || AssetDatabase.GetAssetPath(volume.sharedProfile) != config.VolumeProfilePath)
            {
                Debug.LogError($"{config.DisplayName}: Volume Profile is not isolated.");
                errors++;
            }

            var bossPreview = GameObject.Find(
                "PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            if (bossPreview != null &&
                (bossPreview.transform.localPosition != config.BossLocalPosition ||
                 bossPreview.transform.localScale != config.BossLocalScale))
            {
                Debug.LogError($"{config.DisplayName}: Boss preview is not using its scene-specific placement.");
                errors++;
            }

            return errors;
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (var i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path != scenePath)
                    continue;
                scenes[i] = new EditorBuildSettingsScene(scenePath, true);
                EditorBuildSettings.scenes = scenes.ToArray();
                return;
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
#endif
