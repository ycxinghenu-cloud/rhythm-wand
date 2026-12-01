#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PveEnvironment.Editor
{
    public static class PveBattleBridgeSceneSetup
    {
        public const string ScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_BattleBridge_Prototype.unity";
        private const string WarSmokeMaterialPath =
            "Assets/PVEEnvironment/VFX/BattleBridge/Materials/MAT_BattleBridge_WarSmoke.mat";
        private const string StormCloudMaterialPath =
            "Assets/PVEEnvironment/VFX/BattleBridge/Materials/MAT_BattleBridge_StormClouds.mat";
        private const string SmokeSourceMaterialPath =
            "Assets/PVEEnvironment/VFX/BattleBridge/Materials/MAT_BattleBridge_Smoke.mat";
        private const string WarSmokeObjectName = "VFX_BattleBridgeWarSmoke";
        private const string StormCloudObjectName = "VFX_BattleBridgeStormClouds";
        // Match the original Battle Bridge Boss's visible height and lower silhouette position.
        internal static readonly Vector3 DementorBossLocalPosition = new(0f, 2.339610f, 0f);
        internal static readonly Vector3 DementorBossLocalScale = new(0.514473f, 0.514473f, 1f);

        private static readonly PveIsolatedSceneConfig Config = new()
        {
            DisplayName = "Battle Bridge",
            ScenePath = ScenePath,
            BackgroundPath = "Assets/PVEEnvironment/Background/SPR_PVE_BattleBridge_Base.png",
            DustMaterialPath = "Assets/PVEEnvironment/VFX/BattleBridge/Materials/MAT_BattleBridge_Ash.mat",
            MistMaterialPath = "Assets/PVEEnvironment/VFX/BattleBridge/Materials/MAT_BattleBridge_Smoke.mat",
            VolumeProfilePath = "Assets/PVEEnvironment/Lighting/PVE_BattleBridge_VolumeProfile.asset",
            MistObjectName = "VFX_BattleBridgeSmoke",
            PreviewFileName = "PVE_BattleBridgePreview.png",
            DustMaterialColor = new Color(1f, 0.54f, 0.24f, 0.70f),
            DustColorMin = new Color(0.62f, 0.50f, 0.44f, 0.18f),
            DustColorMax = new Color(1f, 0.60f, 0.22f, 0.62f),
            MistMaterialColor = new Color(0.46f, 0.48f, 0.52f, 0.66f),
            MistColorMin = new Color(0.34f, 0.36f, 0.40f, 0.30f),
            MistColorMax = new Color(0.58f, 0.56f, 0.54f, 0.50f),
            DustEmission = 18f,
            MistEmission = 1.8f,
            MistVelocityX = -0.035f,
            MistVelocityY = 0.018f,
            BossLocalPosition = DementorBossLocalPosition,
            BossLocalScale = DementorBossLocalScale
        };

        [MenuItem("PVE Environment/Battle Bridge/Create or Refresh Scene")]
        public static void CreateOrRefreshScene()
        {
            PveIsolatedSceneBuilder.CreateOrRefresh(Config);
            CreateOrRefreshWarSmoke();
        }

        [MenuItem("PVE Environment/Battle Bridge/Create or Refresh War Smoke")]
        public static void CreateOrRefreshWarSmoke()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!Application.isBatchMode &&
                    !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(ScenePath);
            }

            var environmentVfx = GameObject.Find("PVE_Environment/EnvironmentVFX")?.transform;
            if (environmentVfx == null)
            {
                Debug.LogError("Battle Bridge smoke: EnvironmentVFX was not found.");
                return;
            }

            var oldRoot = environmentVfx.Find(WarSmokeObjectName);
            if (oldRoot != null)
                Object.DestroyImmediate(oldRoot.gameObject);

            var oldCloudRoot = environmentVfx.Find(StormCloudObjectName);
            if (oldCloudRoot != null)
                Object.DestroyImmediate(oldCloudRoot.gameObject);

            var material = GetOrCreateWarSmokeMaterial();
            var cloudMaterial = GetOrCreateStormCloudMaterial();
            if (material == null || cloudMaterial == null)
                return;

            var root = new GameObject(WarSmokeObjectName);
            root.transform.SetParent(environmentVfx, false);

            CreateSmokePlume(
                root.transform,
                "Smoke_LeftGround",
                new Vector3(-3.25f, -0.45f, 0f),
                new Vector2(1.15f, 0.45f),
                2.30f,
                0.10f,
                0.30f,
                material);
            CreateSmokePlume(
                root.transform,
                "Smoke_CenterRuins",
                new Vector3(1.45f, 0.10f, 0f),
                new Vector2(1.40f, 0.52f),
                2.75f,
                -0.07f,
                0.34f,
                material);
            CreateSmokePlume(
                root.transform,
                "Smoke_RightFire",
                new Vector3(3.35f, 1.05f, 0f),
                new Vector2(1.55f, 0.58f),
                3.10f,
                -0.12f,
                0.40f,
                material);

            var cloudRoot = new GameObject(StormCloudObjectName);
            cloudRoot.transform.SetParent(environmentVfx, false);
            CreateStormCloudLayer(
                cloudRoot.transform,
                "Cloud_BackLayer",
                new Vector3(0f, 4.20f, 0f),
                new Vector2(10.8f, 1.25f),
                0.85f,
                0.075f,
                new Vector2(3.4f, 5.4f),
                new Vector2(0.85f, 1.55f),
                0.22f,
                -155,
                cloudMaterial);
            CreateStormCloudLayer(
                cloudRoot.transform,
                "Cloud_FrontLayer",
                new Vector3(0f, 3.65f, 0f),
                new Vector2(10.8f, 1.00f),
                0.68f,
                -0.12f,
                new Vector2(4.2f, 6.8f),
                new Vector2(1.05f, 1.95f),
                0.30f,
                -145,
                cloudMaterial);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log(
                "Battle Bridge war atmosphere created with three dense smoke plumes " +
                "and two moving storm-cloud layers.");
        }

        [MenuItem("PVE Environment/Battle Bridge/Validate Scene")]
        public static void ValidateScene()
        {
            PveIsolatedSceneBuilder.Validate(Config);
            if (GameObject.Find($"PVE_Environment/EnvironmentVFX/{WarSmokeObjectName}") == null)
                Debug.LogError("Battle Bridge validation: scene-specific war smoke is missing.");
            else
                Debug.Log("Battle Bridge validation: scene-specific war smoke is present.");

            if (GameObject.Find($"PVE_Environment/EnvironmentVFX/{StormCloudObjectName}") == null)
                Debug.LogError("Battle Bridge validation: scene-specific moving storm clouds are missing.");
            else
                Debug.Log("Battle Bridge validation: moving storm clouds are present.");
        }

        [MenuItem("PVE Environment/Battle Bridge/Capture Preview")]
        public static void CapturePreview() => PveIsolatedSceneBuilder.CapturePreview(Config);

        private static Material GetOrCreateWarSmokeMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WarSmokeMaterialPath);
            if (material == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(SmokeSourceMaterialPath);
                if (source == null)
                {
                    Debug.LogError(
                        $"Battle Bridge smoke: source material is missing at {SmokeSourceMaterialPath}.");
                    return null;
                }

                material = new Material(source) { name = "MAT_BattleBridge_WarSmoke" };
                AssetDatabase.CreateAsset(material, WarSmokeMaterialPath);
            }

            var smokeTint = new Color(0.29f, 0.28f, 0.28f, 0.90f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", smokeTint);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", smokeTint);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material GetOrCreateStormCloudMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(StormCloudMaterialPath);
            if (material == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(SmokeSourceMaterialPath);
                if (source == null)
                {
                    Debug.LogError(
                        $"Battle Bridge clouds: source material is missing at {SmokeSourceMaterialPath}.");
                    return null;
                }

                material = new Material(source) { name = "MAT_BattleBridge_StormClouds" };
                AssetDatabase.CreateAsset(material, StormCloudMaterialPath);
            }

            var cloudTint = new Color(0.20f, 0.22f, 0.26f, 0.78f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", cloudTint);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", cloudTint);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void CreateSmokePlume(
            Transform parent,
            string name,
            Vector3 localPosition,
            Vector2 shapeSize,
            float emissionRate,
            float horizontalVelocity,
            float verticalVelocity,
            Material material)
        {
            var smokeObject = new GameObject(name);
            smokeObject.transform.SetParent(parent, false);
            smokeObject.transform.localPosition = localPosition;

            var smoke = smokeObject.AddComponent<ParticleSystem>();
            var main = smoke.main;
            main.duration = 16f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.90f, 1.90f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.30f, 0.29f, 0.28f, 0.46f),
                new Color(0.52f, 0.49f, 0.46f, 0.64f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = smoke.emission;
            emission.rateOverTime = emissionRate;

            var shape = smoke.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(shapeSize.x, shapeSize.y, 0.15f);

            var velocity = smoke.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Unity requires all velocity axes to use the same curve mode.
            velocity.x = new ParticleSystem.MinMaxCurve(horizontalVelocity);
            velocity.y = new ParticleSystem.MinMaxCurve(verticalVelocity);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.72f, 0.69f, 0.66f), 0f),
                    new GradientColorKey(new Color(0.36f, 0.36f, 0.38f), 0.72f),
                    new GradientColorKey(new Color(0.25f, 0.26f, 0.28f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.86f, 0.16f),
                    new GradientAlphaKey(0.70f, 0.62f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var sizeOverLifetime = smoke.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.45f),
                    new Keyframe(0.35f, 0.85f),
                    new Keyframe(1f, 1.35f)));

            var noise = smoke.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.strength = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            noise.frequency = 0.18f;
            noise.scrollSpeed = 0.08f;

            var renderer = smoke.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = -70;
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }

        private static void CreateStormCloudLayer(
            Transform parent,
            string name,
            Vector3 localPosition,
            Vector2 shapeSize,
            float emissionRate,
            float horizontalVelocity,
            Vector2 sizeX,
            Vector2 sizeY,
            float maximumAlpha,
            int sortingOrder,
            Material material)
        {
            var cloudObject = new GameObject(name);
            cloudObject.transform.SetParent(parent, false);
            cloudObject.transform.localPosition = localPosition;

            var clouds = cloudObject.AddComponent<ParticleSystem>();
            var main = clouds.main;
            main.duration = 24f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 30f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(sizeX.x, sizeX.y);
            main.startSizeY = new ParticleSystem.MinMaxCurve(sizeY.x, sizeY.y);
            main.startSizeZ = new ParticleSystem.MinMaxCurve(1f);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.16f, 0.16f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.48f, 0.51f, 0.58f, maximumAlpha * 0.65f),
                new Color(0.72f, 0.73f, 0.77f, maximumAlpha));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 70;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = clouds.emission;
            emission.rateOverTime = emissionRate;

            var shape = clouds.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(shapeSize.x, shapeSize.y, 0.12f);

            var velocity = clouds.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Keep all velocity curves in Constant mode to avoid Unity curve-mode errors.
            velocity.x = new ParticleSystem.MinMaxCurve(horizontalVelocity);
            velocity.y = new ParticleSystem.MinMaxCurve(0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLifetime = clouds.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.72f, 0.74f, 0.80f), 0f),
                    new GradientColorKey(new Color(0.40f, 0.43f, 0.50f), 0.62f),
                    new GradientColorKey(new Color(0.30f, 0.32f, 0.38f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.88f, 0.18f),
                    new GradientAlphaKey(0.72f, 0.76f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var noise = clouds.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.High;
            noise.strength = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
            noise.frequency = 0.10f;
            noise.scrollSpeed = 0.055f;

            var renderer = clouds.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
            renderer.sortMode = ParticleSystemSortMode.OldestInFront;
        }
    }
}
#endif
