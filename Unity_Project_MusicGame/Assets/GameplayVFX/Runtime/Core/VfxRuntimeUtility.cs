using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    internal static class VfxRuntimeUtility
    {
        private static Texture2D softDiscTexture;
        private static Texture2D softRingTexture;
        private static Texture2D softLineTexture;
        private static Texture2D flameTexture;

        public static Material CreateLineMaterial(Color color)
        {
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var material = new Material(shader)
            {
                name = "Gameplay VFX Runtime Line",
                color = color,
                renderQueue = 3100
            };
            SetColor(material, color);
            return material;
        }

        public static Material CreateShieldMaterial(Color color)
        {
            var shader = Shader.Find("RhythmWand/GameplayVFX/ShieldFresnel")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default");
            var material = new Material(shader)
            {
                name = "Gameplay VFX Runtime Shield",
                renderQueue = 3100
            };
            SetColor(material, color);
            return material;
        }

        public static Material CreateAdditiveParticleMaterial(
            Color color,
            bool flame = false,
            float intensity = 1.5f)
        {
            var shader = Shader.Find("PVE/CombatVFX/FireAdditive")
                         ?? Shader.Find("Sprites/Default");
            var material = new Material(shader)
            {
                name = flame ? "Gameplay VFX Procedural Flame" : "Gameplay VFX Soft Glow",
                mainTexture = flame ? GetFlameTexture() : GetSoftDiscTexture(),
                renderQueue = 3120
            };
            SetColor(material, color);
            if (material.HasProperty("_Intensity")) material.SetFloat("_Intensity", intensity);
            return material;
        }

        public static Material CreateAdditiveLineMaterial(Color color, float intensity = 1.5f)
        {
            var material = CreateAdditiveParticleMaterial(color, false, intensity);
            material.name = "Gameplay VFX Soft Additive Line";
            material.mainTexture = GetSoftLineTexture();
            return material;
        }

        public static Material CreateSmokeMaterial(Color color)
        {
            var shader = Shader.Find("PVE/CombatVFX/SoftAlpha")
                         ?? Shader.Find("Sprites/Default");
            var material = new Material(shader)
            {
                name = "Gameplay VFX Soft Smoke",
                mainTexture = GetSoftDiscTexture(),
                renderQueue = 3110
            };
            SetColor(material, color);
            return material;
        }

        public static Texture2D GetSoftDiscTextureForUi()
        {
            return GetSoftDiscTexture();
        }

        public static Texture2D GetSoftRingTextureForUi()
        {
            if (softRingTexture != null) return softRingTexture;
            const int size = 128;
            softRingTexture = NewRuntimeTexture(size, size, "VFX Soft Ripple Ring");
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var u = (x + 0.5f) / size * 2f - 1f;
                var v = (y + 0.5f) / size * 2f - 1f;
                var radius = Mathf.Sqrt(u * u + v * v);
                var inner = Smooth01(0.58f, 0.73f, radius);
                var outer = 1f - Smooth01(0.74f, 0.92f, radius);
                var alpha = Mathf.Clamp01(inner * outer);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            FinishRuntimeTexture(softRingTexture, pixels);
            return softRingTexture;
        }

        public static void SetColor(Material material, Color color)
        {
            if (material == null) return;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            material.color = color;
        }

        public static ParticleSystem CreateParticleSystem(
            Transform parent,
            string name,
            Material material,
            int maxParticles = 256)
        {
            var target = new GameObject(name);
            target.transform.SetParent(parent, false);
            var system = target.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.stopAction = ParticleSystemStopAction.None;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            return system;
        }

        public static void ConfigureBurst(
            ParticleSystem system,
            Color color,
            int count,
            float lifetime,
            float speed,
            float size)
        {
            var main = system.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.65f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.45f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.45f, size);
            main.startColor = color;
            var emission = system.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 1, 1000)) });
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.01f, size * 0.35f);
        }

        public static GameObject CreatePrimitiveWithoutCollider(PrimitiveType type, string name, Transform parent)
        {
            var target = GameObject.CreatePrimitive(type);
            target.name = name;
            target.transform.SetParent(parent, false);
            var collider = target.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            return target;
        }

        public static void SetLayerRecursively(GameObject target, int layer)
        {
            if (target == null || layer < 0 || layer > 31) return;
            target.layer = layer;
            foreach (Transform child in target.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private static Texture2D GetSoftDiscTexture()
        {
            if (softDiscTexture != null) return softDiscTexture;
            const int size = 128;
            softDiscTexture = NewRuntimeTexture(size, size, "VFX Soft Disc");
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var u = (x + 0.5f) / size * 2f - 1f;
                var v = (y + 0.5f) / size * 2f - 1f;
                var radius = Mathf.Sqrt(u * u + v * v);
                var alpha = 1f - Smooth01(0.18f, 1f, radius);
                alpha *= alpha;
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            FinishRuntimeTexture(softDiscTexture, pixels);
            return softDiscTexture;
        }

        private static Texture2D GetSoftLineTexture()
        {
            if (softLineTexture != null) return softLineTexture;
            const int width = 8;
            const int height = 64;
            softLineTexture = NewRuntimeTexture(width, height, "VFX Soft Line");
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            {
                var v = Mathf.Abs((y + 0.5f) / height * 2f - 1f);
                var alpha = 1f - Smooth01(0.05f, 1f, v);
                alpha *= alpha;
                for (var x = 0; x < width; x++)
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
            FinishRuntimeTexture(softLineTexture, pixels);
            return softLineTexture;
        }

        private static Texture2D GetFlameTexture()
        {
            if (flameTexture != null) return flameTexture;
            const int width = 128;
            const int height = 256;
            flameTexture = NewRuntimeTexture(width, height, "VFX Procedural Flame");
            var pixels = new Color32[width * height];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var u = (x + 0.5f) / width;
                var v = (y + 0.5f) / height;
                var centerDistance = Mathf.Abs(u * 2f - 1f);
                var noise = Mathf.PerlinNoise(u * 4.7f + v * 0.6f, v * 7.3f);
                var widthAtHeight = Mathf.Lerp(0.78f, 0.055f, Mathf.Pow(v, 0.72f));
                widthAtHeight += (noise - 0.5f) * Mathf.Lerp(0.24f, 0.08f, v);
                var body = 1f - Smooth01(widthAtHeight * 0.58f, widthAtHeight, centerDistance);
                var baseFade = Smooth01(0f, 0.075f, v);
                var tipFade = 1f - Smooth01(0.78f, 1f, v);
                var alpha = Mathf.Clamp01(body * baseFade * tipFade * Mathf.Lerp(0.72f, 1f, noise));
                alpha = Mathf.Pow(alpha, 1.25f);
                pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }
            FinishRuntimeTexture(flameTexture, pixels);
            return flameTexture;
        }

        private static Texture2D NewRuntimeTexture(int width, int height, string name)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        private static void FinishRuntimeTexture(Texture2D texture, Color32[] pixels)
        {
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
        }

        private static float Smooth01(float min, float max, float value)
        {
            var t = Mathf.Clamp01((value - min) / Mathf.Max(0.0001f, max - min));
            return t * t * (3f - 2f * t);
        }
    }
}
