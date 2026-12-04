#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PveEnvironment.Editor
{
    /// <summary>
    /// Creates the environment-only PVE prototype scene used by the scene artist.
    /// It deliberately contains no boss, player, UI, note-judgement or gameplay code.
    /// </summary>
    public static class PveEnvironmentSetup
    {
        private const string RootFolder = "Assets/PVEEnvironment";
        private const string SceneFolder = RootFolder + "/Scenes";
        private const string ScenePath = SceneFolder + "/PVE_Environment_Prototype.unity";
        private const string MaterialsFolder = RootFolder + "/Materials";
        private const string LightingFolder = RootFolder + "/Lighting";
        private const string BaseBackgroundPath = RootFolder + "/Background/SPR_PVE_GreatHall_Base.png";
        private const string GreatHallDustMaterialPath =
            RootFolder + "/VFX/GreatHall/Materials/MAT_AmbientDust_Soft.mat";
        private static readonly Vector3 GreatHallBossLocalPosition =
            new(0f, 2.85f, 0f);
        private static readonly Vector3 GreatHallBossLocalScale =
            new(0.68f, 0.68f, 1f);

        private static readonly string[] RequiredFolders =
        {
            "Background",
            "Documentation",
            "Editor",
            "Lighting",
            "Materials",
            "Scenes",
            "VFX"
        };

        [MenuItem("PVE Environment/Great Hall/Create or Open Scene")]
        public static void CreateOrOpenPrototypeScene()
        {
            EnsureFolders();

            var existingScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            if (existingScene != null)
            {
                EditorSceneManager.OpenScene(ScenePath);
                Notify(
                    "PVE Environment",
                    "The prototype scene already exists and has been opened. No content was overwritten.",
                    "OK");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = CreateObject("PVE_Environment", null);
            var background = CreateObject("Background", root.transform);
            var environmentVfx = CreateObject("EnvironmentVFX", root.transform);
            var gameplayAnchors = CreateObject("GameplayAnchors", root.transform);
            var previewOnly = CreateObject("PreviewOnly", root.transform);
            var postProcessing = CreateObject("PostProcessing", root.transform);

            CreateBackgroundSlots(background.transform);
            CreateGameplayAnchors(gameplayAnchors.transform);
            CreatePreviewObjects(previewOnly.transform);
            CreateAmbientDust(environmentVfx.transform);
            CreatePostProcessing(postProcessing.transform);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath));
            Notify(
                "PVE Environment",
                "Prototype scene created successfully.\n\n" +
                "Next: replace the empty BG_ SpriteRenderer slots with your background artwork. " +
                "BossSizePlaceholder is composition-only; the real boss will later be attached to BossAnchor.",
                "OK");
        }

        [MenuItem("PVE Environment/Great Hall/Validate Scene")]
        public static void ValidateOpenPrototypeScene()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
                if (sceneAsset != null)
                    EditorSceneManager.OpenScene(ScenePath);
            }

            var errors = 0;
            errors += Require("PVE_Environment");
            errors += Require("PVE_Environment/Background");
            errors += Require("PVE_Environment/EnvironmentVFX");
            errors += Require("PVE_Environment/GameplayAnchors/BossAnchor");
            errors += Require("PVE_Environment/GameplayAnchors/ArenaCenter");
            errors += Require("PVE_Environment/PreviewOnly/Preview_P1Camera");
            errors += Require("PVE_Environment/PreviewOnly/Preview_P2Camera");
            errors += Require("PVE_Environment/PostProcessing/GlobalVolume_PVE");

            var p1 = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera")?.GetComponent<Camera>();
            var p2 = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P2Camera")?.GetComponent<Camera>();
            var single = Object.FindFirstObjectByType<PveViewModeController>()?.IsSinglePlayer == true;
            var expectedViewport = single ? new Rect(0, 0, 1, 1) : new Rect(0, 0, 0.5f, 1);
            if (p1 == null || !p1.enabled || !p1.orthographic || p1.rect != expectedViewport)
            {
                Debug.LogError("PVE validation: Preview_P1Camera must match the current single/split viewport.");
                errors++;
            }
            if (p2 == null || !p2.orthographic || p2.enabled == single || p2.rect != new Rect(0.5f, 0f, 0.5f, 1f))
            {
                Debug.LogError("PVE validation: Preview_P2Camera must be orthographic and use the right half viewport.");
                errors++;
            }

            Notify(
                "PVE Environment Validation",
                errors == 0
                    ? "Validation passed. The required environment hierarchy and preview cameras are present."
                    : $"Validation found {errors} issue(s). Open the Console for details.",
                "OK");
        }

        [MenuItem("PVE Environment/Great Hall/Apply Boss Preview Placement")]
        public static void ApplyGreatHallBossPreviewPlacement()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath);

            var bossPreview = GameObject.Find(
                "PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview");
            if (bossPreview == null)
            {
                Debug.LogWarning("Great Hall: optional BossVideoPreview is absent.");
                return;
            }

            bossPreview.transform.localPosition = GreatHallBossLocalPosition;
            bossPreview.transform.localRotation = Quaternion.identity;
            bossPreview.transform.localScale = GreatHallBossLocalScale;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("Great Hall Boss preview placement applied without changing another scene.");
        }

        [MenuItem("PVE Environment/Great Hall/Import and Assign Base Background")]
        public static void ImportAndAssignBaseBackground()
        {
            var importer = AssetImporter.GetAtPath(BaseBackgroundPath) as TextureImporter;
            if (importer == null)
            {
                Notify(
                    "PVE Environment",
                    $"Background image not found at:\n{BaseBackgroundPath}",
                    "OK");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 123.125f;
            var textureSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(textureSettings);
            textureSettings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(textureSettings);
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
            // Keep the full-screen painted background uncompressed. Block compression
            // is very visible on the stained-glass gradients and creates a pixel-art look.
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            if (EditorSceneManager.GetActiveScene().path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath);

            var target = GameObject.Find("PVE_Environment/Background/BG_Arena");
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BaseBackgroundPath);
            if (target == null || sprite == null)
            {
                Debug.LogError("PVE background import: BG_Arena or the imported Sprite could not be found.");
                return;
            }

            var renderer = target.GetComponent<SpriteRenderer>() ?? target.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.white;
            renderer.sortingOrder = -200;
            target.transform.localPosition = Vector3.zero;
            target.transform.localRotation = Quaternion.identity;
            target.transform.localScale = Vector3.one;

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();

            Selection.activeGameObject = target;
            Notify(
                "PVE Environment",
                "The formal base background has been imported and assigned to BG_Arena. " +
                "It is sized for one 8:9 half-screen at Orthographic Size 5.4.",
                "OK");
        }

        private static void Notify(string title, string message, string ok)
        {
            if (Application.isBatchMode)
                Debug.Log($"{title}: {message}");
            else
                EditorUtility.DisplayDialog(title, message, ok);
        }

        private static int Require(string hierarchyPath)
        {
            if (GameObject.Find(hierarchyPath) != null)
                return 0;

            Debug.LogError($"PVE validation: missing required object '{hierarchyPath}'.");
            return 1;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(RootFolder))
                AssetDatabase.CreateFolder("Assets", "PVEEnvironment");

            foreach (var folder in RequiredFolders)
            {
                var path = RootFolder + "/" + folder;
                if (!AssetDatabase.IsValidFolder(path))
                    AssetDatabase.CreateFolder(RootFolder, folder);
            }
        }

        private static GameObject CreateObject(string name, Transform parent)
        {
            var result = new GameObject(name);
            if (parent != null)
                result.transform.SetParent(parent, false);
            return result;
        }

        private static void CreateBackgroundSlots(Transform parent)
        {
            CreateSpriteSlot(parent, "BG_Sky", -500);
            CreateSpriteSlot(parent, "BG_FarCastle", -400);
            CreateSpriteSlot(parent, "BG_MidArchitecture", -300);
            CreateSpriteSlot(parent, "BG_Arena", -200);
            CreateSpriteSlot(parent, "BG_BackFog", -100);
            CreateSpriteSlot(parent, "BG_Foreground", 200);
        }

        private static void CreateSpriteSlot(Transform parent, string name, int sortingOrder)
        {
            var slot = CreateObject(name, parent);
            var renderer = slot.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = sortingOrder;
        }

        private static void CreateGameplayAnchors(Transform parent)
        {
            var boss = CreateObject("BossAnchor", parent);
            boss.transform.position = new Vector3(0f, -2f, 0f);

            var arena = CreateObject("ArenaCenter", parent);
            arena.transform.position = new Vector3(0f, -2.5f, 0f);

            var p1 = CreateObject("P1ViewAnchor", parent);
            p1.transform.position = new Vector3(0f, 0f, -10f);

            var p2 = CreateObject("P2ViewAnchor", parent);
            p2.transform.position = new Vector3(0f, 0f, -10f);

            CreateObject("SharedEnvironmentVFXAnchor", parent);
        }

        private static void CreatePreviewObjects(Transform parent)
        {
            CreatePreviewCamera(parent, "Preview_P1Camera", new Rect(0f, 0f, 0.5f, 1f), true);
            CreatePreviewCamera(parent, "Preview_P2Camera", new Rect(0.5f, 0f, 0.5f, 1f), false);

            var placeholder = GameObject.CreatePrimitive(PrimitiveType.Quad);
            placeholder.name = "BossSizePlaceholder";
            placeholder.transform.SetParent(parent, false);
            placeholder.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            placeholder.transform.localScale = new Vector3(3.2f, 5f, 1f);
            var collider = placeholder.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            var renderer = placeholder.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetOrCreateTransparentMaterial(
                "MAT_Preview_BossPlaceholder",
                new Color(0.55f, 0.2f, 0.85f, 0.22f));
            renderer.sortingOrder = 50;
        }

        private static void CreatePreviewCamera(Transform parent, string name, Rect viewport, bool addAudioListener)
        {
            var cameraObject = CreateObject(name, parent);
            cameraObject.transform.localPosition = new Vector3(0f, 0f, -10f);

            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5.4f;
            camera.rect = viewport;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.018f, 0.028f, 0.065f, 1f);
            camera.allowHDR = true;

            var additionalData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            additionalData.renderPostProcessing = true;

            if (addAudioListener)
                cameraObject.AddComponent<AudioListener>();
        }

        private static void CreateAmbientDust(Transform parent)
        {
            var dust = CreateObject("VFX_AmbientDust", parent);
            var particles = dust.AddComponent<ParticleSystem>();

            var main = particles.main;
            main.duration = 10f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.45f, 0.65f, 1f, 0.15f),
                new Color(0.8f, 0.55f, 1f, 0.35f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 250;

            var emission = particles.emission;
            emission.rateOverTime = 14f;

            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9f, 10f, 0.2f);

            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetOrCreateTransparentMaterialAtPath(
                GreatHallDustMaterialPath,
                "MAT_AmbientDust_Soft",
                new Color(0.65f, 0.78f, 1f, 0.5f));
            renderer.sortingOrder = -50;
        }

        private static void CreatePostProcessing(Transform parent)
        {
            const string profilePath = LightingFolder + "/PVE_Environment_VolumeProfile.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);

                var tonemapping = profile.Add<Tonemapping>(true);
                tonemapping.mode.Override(TonemappingMode.ACES);

                var bloom = profile.Add<Bloom>(true);
                bloom.intensity.Override(0.3f);
                bloom.threshold.Override(1f);

                var colorAdjustments = profile.Add<ColorAdjustments>(true);
                colorAdjustments.contrast.Override(10f);

                var vignette = profile.Add<Vignette>(true);
                vignette.intensity.Override(0.18f);
                vignette.smoothness.Override(0.4f);
            }

            var volumeObject = CreateObject("GlobalVolume_PVE", parent);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.sharedProfile = profile;
        }

        private static Material GetOrCreateTransparentMaterial(string name, Color color)
        {
            var path = MaterialsFolder + "/" + name + ".mat";
            return GetOrCreateTransparentMaterialAtPath(path, name, color);
        }

        private static Material GetOrCreateTransparentMaterialAtPath(
            string path,
            string name,
            Color color)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Unlit/Color")
                         ?? Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = name };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            material.color = color;

            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;

            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
#endif
