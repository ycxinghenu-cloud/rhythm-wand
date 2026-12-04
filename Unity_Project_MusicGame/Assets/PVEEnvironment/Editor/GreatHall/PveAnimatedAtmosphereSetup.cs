#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PveEnvironment.Editor
{
    public static class PveAnimatedAtmosphereSetup
    {
        private const string ScenePath = "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity";
        private const string FlamePath = "Assets/PVEEnvironment/VFX/GreatHall/Textures/SPR_VFX_CandleFlame.png";
        private const string StarPath = "Assets/PVEEnvironment/VFX/GreatHall/Textures/SPR_VFX_StarGlint.png";
        private const string DustTexturePath = "Assets/PVEEnvironment/VFX/Common/Textures/TEX_SoftDust.png";
        private const string DustMaterialPath = "Assets/PVEEnvironment/VFX/GreatHall/Materials/MAT_AmbientDust_Soft.mat";

        // Pixel positions measured on the 1182 x 1330 background reference.
        private static readonly Vector2[] CandlePixels =
        {
            new(79, 82), new(1103, 82),
            new(184, 142), new(998, 142),
            new(297, 220), new(885, 220),
            new(73, 302), new(1109, 302),
            new(357, 382), new(825, 382),
            new(446, 438), new(736, 438),
            new(518, 486), new(664, 486),
            new(118, 458), new(1064, 458),
            new(220, 505), new(962, 505),
            new(342, 523), new(840, 523),
            new(286, 610), new(896, 610)
        };

        private static readonly Vector2[] StarPixels =
        {
            new(548, 168), new(630, 218), new(585, 285),
            new(425, 230), new(752, 246),
            new(342, 285), new(838, 300),
            new(128, 350), new(1054, 350)
        };

        [MenuItem("PVE Environment/Great Hall/Create or Refresh Animated Atmosphere")]
        public static void CreateOrRefreshAnimatedAtmosphere()
        {
            ImportSprite(FlamePath);
            ImportSprite(StarPath);

            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(ScenePath);
            }

            var environmentVfx = GameObject.Find("PVE_Environment/EnvironmentVFX");
            if (environmentVfx == null)
            {
                Debug.LogError("PVE atmosphere: PVE_Environment/EnvironmentVFX was not found.");
                return;
            }

            var oldRoot = environmentVfx.transform.Find("AnimatedAtmosphere");
            if (oldRoot != null)
                Object.DestroyImmediate(oldRoot.gameObject);

            var root = CreateObject("AnimatedAtmosphere", environmentVfx.transform);
            var stars = CreateObject("Layer_WindowStars_Order_-150", root.transform);
            var flames = CreateObject("Layer_CandleFlames_Order_-40", root.transform);
            ConfigureSmoothAmbientDust(environmentVfx.transform);

            var flameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(FlamePath);
            var starSprite = AssetDatabase.LoadAssetAtPath<Sprite>(StarPath);
            if (flameSprite == null || starSprite == null)
            {
                Debug.LogError("PVE atmosphere: the transparent VFX sprites could not be loaded.");
                return;
            }

            for (var i = 0; i < StarPixels.Length; i++)
            {
                var scale = Vector3.one * Mathf.Lerp(0.055f, 0.095f, Hash01(i + 101));
                CreateAnimatedSprite(
                    stars.transform,
                    $"StarGlint_{i + 1:00}",
                    starSprite,
                    PixelToWorld(StarPixels[i]),
                    scale,
                    -150,
                    new Color(0.88f, 1.05f, 1.45f, 0f),
                    PveAmbientSpriteAnimator.AnimationMode.StarTwinkle,
                    i * 0.137f,
                    Mathf.Lerp(0.12f, 0.24f, Hash01(i + 211)),
                    0f,
                    Mathf.Lerp(0.45f, 0.9f, Hash01(i + 307)),
                    0f);
            }

            for (var i = 0; i < CandlePixels.Length; i++)
            {
                var depthScale = Mathf.Lerp(0.048f, 0.082f, CandlePixels[i].y / 1330f);
                var scale = new Vector3(depthScale, depthScale, 1f);
                CreateAnimatedSprite(
                    flames.transform,
                    $"CandleFlame_{i + 1:00}",
                    flameSprite,
                    PixelToWorld(CandlePixels[i]),
                    scale,
                    -40,
                    new Color(1.35f, 1.05f, 0.82f, 0.72f),
                    PveAmbientSpriteAnimator.AnimationMode.CandleFlame,
                    i * 1.731f + 0.37f,
                    Mathf.Lerp(0.75f, 1.35f, Hash01(i + 401)),
                    0.22f,
                    Mathf.Lerp(0.62f, 0.92f, Hash01(i + 503)),
                    Mathf.Lerp(2.5f, 6f, Hash01(i + 601)));
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            Notify(
                "PVE Animated Atmosphere",
                $"Created {CandlePixels.Length} non-pixel candle flames and {StarPixels.Length} window stars. Press Play to preview the animation.");
        }

        [MenuItem("PVE Environment/Great Hall/Fix Smooth Non-Pixel VFX")]
        public static void FixSmoothNonPixelVfx()
        {
            ImportSprite(FlamePath);
            ImportSprite(StarPath);

            if (EditorSceneManager.GetActiveScene().path != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(ScenePath);
            }

            var environmentVfx = GameObject.Find("PVE_Environment/EnvironmentVFX");
            if (environmentVfx == null)
            {
                Debug.LogError("PVE smooth VFX: EnvironmentVFX was not found.");
                return;
            }

            ConfigureSmoothAmbientDust(environmentVfx.transform);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            Notify(
                "PVE Smooth VFX",
                "VFX textures are now uncompressed at up to 2048px, and ambient dust uses a soft radial texture instead of solid square particles.");
        }

        [MenuItem("PVE Environment/Great Hall/Capture Atmosphere Preview")]
        public static void CaptureAtmospherePreview()
        {
            if (EditorSceneManager.GetActiveScene().path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath);

            var camera = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera")?.GetComponent<Camera>();
            var starRoot = GameObject.Find("PVE_Environment/EnvironmentVFX/AnimatedAtmosphere/Layer_WindowStars_Order_-150");
            var placeholder = GameObject.Find("PVE_Environment/PreviewOnly/BossSizePlaceholder");
            if (camera == null || starRoot == null)
            {
                Debug.LogError("PVE preview: the P1 camera or animated star layer was not found.");
                return;
            }

            var stars = starRoot.GetComponentsInChildren<SpriteRenderer>(true);
            var originalStarColors = new Color[stars.Length];
            for (var i = 0; i < stars.Length; i++)
            {
                originalStarColors[i] = stars[i].color;
                var color = stars[i].color;
                color.a = 0.75f;
                stars[i].color = color;
            }

            var oldRect = camera.rect;
            var oldTarget = camera.targetTexture;
            var oldPlaceholderState = placeholder != null && placeholder.activeSelf;
            if (placeholder != null)
                placeholder.SetActive(false);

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

                var outputPath = Path.GetFullPath("Logs/PVE_AtmospherePreview.png");
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                File.WriteAllBytes(outputPath, image.EncodeToPNG());
                Debug.Log($"PVE preview saved to: {outputPath}");
            }
            finally
            {
                RenderTexture.active = null;
                camera.targetTexture = oldTarget;
                camera.rect = oldRect;
                if (placeholder != null)
                    placeholder.SetActive(oldPlaceholderState);
                for (var i = 0; i < stars.Length; i++)
                    stars[i].color = originalStarColors[i];
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
            }
        }

        private static void ImportSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 512f;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.compressionQuality = 100;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void ConfigureSmoothAmbientDust(Transform environmentVfx)
        {
            CreateSoftDustTexture();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(DustTexturePath);
            if (texture == null)
            {
                Debug.LogError("PVE smooth VFX: soft dust texture could not be created.");
                return;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(DustMaterialPath);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                             ?? Shader.Find("Universal Render Pipeline/Unlit")
                             ?? Shader.Find("Particles/Standard Unlit");
                material = new Material(shader) { name = "MAT_AmbientDust_Soft" };
                AssetDatabase.CreateAsset(material, DustMaterialPath);
            }

            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.62f, 0.76f, 1f, 0.32f));
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", new Color(0.62f, 0.76f, 1f, 0.32f));
            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);

            var dust = environmentVfx.Find("VFX_AmbientDust");
            if (dust == null)
                return;

            var particles = dust.GetComponent<ParticleSystem>();
            var particleRenderer = dust.GetComponent<ParticleSystemRenderer>();
            if (particles == null || particleRenderer == null)
                return;

            var main = particles.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.46f, 0.66f, 1f, 0.06f),
                new Color(0.82f, 0.64f, 1f, 0.2f));
            var emission = particles.emission;
            emission.rateOverTime = 7f;
            particleRenderer.sharedMaterial = material;
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.sortingOrder = -50;
            dust.gameObject.SetActive(true);
        }

        private static void CreateSoftDustTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var distance = Mathf.Sqrt(dx * dx + dy * dy);
                    var alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 2.6f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(Path.GetFullPath(DustTexturePath), texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(DustTexturePath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(DustTexturePath) as TextureImporter;
            if (importer == null)
                return;
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static GameObject CreateObject(string name, Transform parent)
        {
            var result = new GameObject(name);
            result.transform.SetParent(parent, false);
            return result;
        }

        private static void CreateAnimatedSprite(
            Transform parent,
            string name,
            Sprite sprite,
            Vector3 position,
            Vector3 scale,
            int sortingOrder,
            Color color,
            PveAmbientSpriteAnimator.AnimationMode mode,
            float seed,
            float speed,
            float minimumAlpha,
            float maximumAlpha,
            float swayDegrees)
        {
            var item = CreateObject(name, parent);
            item.transform.localPosition = position;
            item.transform.localScale = scale;

            var renderer = item.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            renderer.color = color;

            var animator = item.AddComponent<PveAmbientSpriteAnimator>();
            animator.Configure(mode, seed, speed, minimumAlpha, maximumAlpha, swayDegrees, scale);
        }

        private static Vector3 PixelToWorld(Vector2 pixel)
        {
            const float imageWidth = 1182f;
            const float imageHeight = 1330f;
            const float worldWidth = 9.6f;
            const float worldHeight = 10.8f;
            return new Vector3(
                (pixel.x / imageWidth - 0.5f) * worldWidth,
                (0.5f - pixel.y / imageHeight) * worldHeight,
                0f);
        }

        private static float Hash01(int value)
        {
            return Mathf.Abs(Mathf.Sin(value * 12.9898f) * 43758.5453f) % 1f;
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
