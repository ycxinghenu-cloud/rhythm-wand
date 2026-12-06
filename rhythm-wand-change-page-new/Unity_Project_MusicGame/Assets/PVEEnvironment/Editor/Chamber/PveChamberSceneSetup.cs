#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PveEnvironment.Editor
{
    public static class PveChamberSceneSetup
    {
        public const string ScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_Chamber_Prototype.unity";
        private const string WaterDropMaterialPath =
            "Assets/PVEEnvironment/VFX/Chamber/Materials/MAT_Chamber_WaterDroplets.mat";
        private const string SharedParticleMaterialPath =
            "Assets/PVEEnvironment/VFX/Common/Materials/MAT_SoftParticle_Base.mat";
        private const string WaterDropObjectName = "VFX_ChamberCeilingDrips";
        // Match the original Chamber Boss's visible height and foot position.
        internal static readonly Vector3 SnakeBossLocalPosition = new(0f, 2.483283f, 0f);
        internal static readonly Vector3 SnakeBossLocalScale = new(0.415512f, 0.415512f, 1f);

        private static readonly PveIsolatedSceneConfig Config = new()
        {
            DisplayName = "Chamber",
            ScenePath = ScenePath,
            BackgroundPath = "Assets/PVEEnvironment/Background/SPR_PVE_Chamber_Base.png",
            DustMaterialPath = "Assets/PVEEnvironment/VFX/Chamber/Materials/MAT_Chamber_Dust.mat",
            MistMaterialPath = WaterDropMaterialPath,
            VolumeProfilePath = "Assets/PVEEnvironment/Lighting/PVE_Chamber_VolumeProfile.asset",
            MistObjectName = "VFX_ChamberMist",
            EnableMist = false,
            PreviewFileName = "PVE_ChamberPreview.png",
            DustMaterialColor = new Color(0.42f, 0.90f, 0.58f, 0.72f),
            DustColorMin = new Color(0.24f, 0.64f, 0.42f, 0.20f),
            DustColorMax = new Color(0.62f, 1f, 0.76f, 0.58f),
            MistMaterialColor = new Color(0.26f, 0.62f, 0.44f, 0.66f),
            MistColorMin = new Color(0.22f, 0.48f, 0.34f, 0.32f),
            MistColorMax = new Color(0.42f, 0.76f, 0.56f, 0.52f),
            DustEmission = 14f,
            MistEmission = 1.7f,
            MistVelocityX = 0.025f,
            MistVelocityY = 0.008f,
            BossLocalPosition = SnakeBossLocalPosition,
            BossLocalScale = SnakeBossLocalScale
        };

        [MenuItem("PVE Environment/Chamber/Create or Refresh Scene")]
        public static void CreateOrRefreshScene()
        {
            PveIsolatedSceneBuilder.CreateOrRefresh(Config);
            CreateOrRefreshCeilingDrips();
        }

        [MenuItem("PVE Environment/Chamber/Create or Refresh Ceiling Drips")]
        public static void CreateOrRefreshCeilingDrips()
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
                Debug.LogError("Chamber drips: EnvironmentVFX was not found.");
                return;
            }

            var oldMist = environmentVfx.Find("VFX_ChamberMist");
            if (oldMist != null)
                Object.DestroyImmediate(oldMist.gameObject);

            var oldDrips = environmentVfx.Find(WaterDropObjectName);
            if (oldDrips != null)
                Object.DestroyImmediate(oldDrips.gameObject);

            var material = GetOrCreateWaterDropMaterial();
            if (material == null)
                return;

            var root = new GameObject(WaterDropObjectName);
            root.transform.SetParent(environmentVfx, false);
            CreateDripLayer(
                root.transform,
                "Drips_Back_Order_-35",
                0.72f,
                0.028f,
                0.048f,
                -1.45f,
                -35,
                new Color(0.66f, 0.86f, 0.94f, 0.60f),
                material);
            CreateDripLayer(
                root.transform,
                "Drips_Front_Order_120",
                0.24f,
                0.040f,
                0.065f,
                -1.85f,
                120,
                new Color(0.78f, 0.94f, 1f, 0.78f),
                material);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("Chamber ceiling drips created; the former green mist is disabled.");
        }

        [MenuItem("PVE Environment/Chamber/Validate Scene")]
        public static void ValidateScene()
        {
            PveIsolatedSceneBuilder.Validate(Config);
            var oldMist = GameObject.Find("PVE_Environment/EnvironmentVFX/VFX_ChamberMist");
            var drips = GameObject.Find(
                $"PVE_Environment/EnvironmentVFX/{WaterDropObjectName}");
            if (oldMist != null)
                Debug.LogError("Chamber validation: the removed green mist still exists.");
            if (drips == null)
                Debug.LogError("Chamber validation: ceiling drips are missing.");
            else if (oldMist == null)
                Debug.Log("Chamber validation: sparse ceiling drips are present and green mist is absent.");
        }

        [MenuItem("PVE Environment/Chamber/Capture Preview")]
        public static void CapturePreview() => PveIsolatedSceneBuilder.CapturePreview(Config);

        private static Material GetOrCreateWaterDropMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WaterDropMaterialPath);
            if (material == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(SharedParticleMaterialPath);
                if (source == null)
                {
                    Debug.LogError(
                        $"Chamber drips: shared particle material is missing at {SharedParticleMaterialPath}.");
                    return null;
                }

                material = new Material(source) { name = "MAT_Chamber_WaterDroplets" };
                AssetDatabase.CreateAsset(material, WaterDropMaterialPath);
            }

            var tint = new Color(0.70f, 0.90f, 1f, 0.86f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", tint);
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", tint);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void CreateDripLayer(
            Transform parent,
            string name,
            float emissionRate,
            float minimumSize,
            float maximumSize,
            float fallSpeed,
            int sortingOrder,
            Color color,
            Material material)
        {
            var dripObject = new GameObject(name);
            dripObject.transform.SetParent(parent, false);
            dripObject.transform.localPosition = new Vector3(0f, 5.45f, 0f);

            var drips = dripObject.AddComponent<ParticleSystem>();
            var main = drips.main;
            main.duration = 12f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(minimumSize, maximumSize);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(color.r, color.g, color.b, color.a * 0.58f),
                color);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 28;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = drips.emission;
            emission.rateOverTime = emissionRate;

            var shape = drips.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9.2f, 0.15f, 0.12f);

            var velocity = drips.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // All axes stay in Constant mode to satisfy Unity's particle requirement.
            velocity.x = new ParticleSystem.MinMaxCurve(0.018f);
            velocity.y = new ParticleSystem.MinMaxCurve(fallSpeed);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var colorOverLifetime = drips.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(0.80f, 0.94f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.92f, 0.08f),
                    new GradientAlphaKey(0.72f, 0.82f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fade);

            var renderer = drips.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 4.8f;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
        }
    }
}
#endif
