using UnityEngine;

namespace MusicGame.MotionDemo
{
    public enum DirectionNoteState
    {
        Pending,
        Success,
        Failed
    }

    /// <summary>
    /// Owns the world-space sphere for a note. The RectTransform is retained
    /// only as an invisible screen-space anchor; no arrow or star text is
    /// created so the sphere and judge lanes are the complete presentation.
    /// </summary>
    public sealed class DirectionNoteView : MonoBehaviour
    {
        private RectTransform rectTransform;
        private bool central;
        private Camera worldCamera;
        private GameObject sphere;
        private Renderer sphereRenderer;
        private Material sphereMaterial;
        private Color baseColor = Color.white;
        private bool breakPlayed;

        public void Configure(Direction8 direction, Font font, bool isCentral = false, Camera camera = null)
        {
            rectTransform = GetComponent<RectTransform>() ?? gameObject.AddComponent<RectTransform>();
            central = isCentral;
            worldCamera = camera;
            if (worldCamera != null) CreateSphere();
        }

        public void SetRadialProgress(Direction8 direction, float progress, float spawnRadius, float judgeRadius, Vector2 panelSize)
        {
            progress = Mathf.Clamp01(progress);
            var radius = Mathf.Lerp(spawnRadius, judgeRadius, progress);
            var edge = Direction8Utility.ToEdgeVector(direction);
            SetHudPosition(new Vector2(edge.x * panelSize.x * radius, edge.y * panelSize.y * radius));
            UpdateSphere(new Vector2(0.5f + edge.x * radius, 0.5f + edge.y * radius),
                Mathf.Lerp(12f, 2.35f, progress), Mathf.Lerp(0.08f, 0.34f, progress));
        }

        public void SetCentralProgress(float progress, float spawnRadius, float targetRadius, Vector2 panelSize)
        {
            progress = Mathf.Clamp01(progress);
            var radius = Mathf.Lerp(spawnRadius, targetRadius, progress);
            SetHudPosition(new Vector2(0f, panelSize.y * radius));
            UpdateSphere(new Vector2(0.5f, 0.5f + radius),
                Mathf.Lerp(12f, 2.35f, progress), Mathf.Lerp(0.08f, 0.34f, progress));
        }

        public void SetState(DirectionNoteState state)
        {
            if (state == DirectionNoteState.Success)
            {
                baseColor = new Color(0.25f, 1f, 0.35f);
                if (!breakPlayed) PlayBreakEffect();
            }
            else if (state == DirectionNoteState.Failed)
            {
                baseColor = new Color(1f, 0.2f, 0.2f);
                if (sphereMaterial != null) sphereMaterial.color = baseColor;
            }
        }

        private void SetHudPosition(Vector2 position)
        {
            if (rectTransform == null) return;
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.anchoredPosition = position;
            rectTransform.sizeDelta = Vector2.zero;
        }

        private void CreateSphere()
        {
            sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = $"{name} 3D Sphere";
            sphere.layer = GetCameraLayer(worldCamera);
            var collider = sphere.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            var shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                sphereMaterial = new Material(shader);
                sphereMaterial.color = baseColor;
                sphereMaterial.SetFloat("_Metallic", 0.05f);
                sphereMaterial.SetFloat("_Smoothness", 0.82f);
                sphere.GetComponent<Renderer>().sharedMaterial = sphereMaterial;
            }
            sphereRenderer = sphere.GetComponent<Renderer>();
        }

        private void UpdateSphere(Vector2 viewportPosition, float depth, float diameter)
        {
            if (sphere == null || worldCamera == null || breakPlayed) return;
            sphere.transform.position = worldCamera.ViewportToWorldPoint(
                new Vector3(viewportPosition.x, viewportPosition.y, depth));
            sphere.transform.localScale = Vector3.one * diameter;
            sphereRenderer.enabled = viewportPosition.x >= -0.05f && viewportPosition.x <= 1.05f
                && viewportPosition.y >= -0.05f && viewportPosition.y <= 1.05f;
        }

        private void PlayBreakEffect()
        {
            breakPlayed = true;
            if (sphereRenderer != null) sphereRenderer.enabled = false;
            if (sphere == null || sphereMaterial == null) return;

            var burstObject = new GameObject($"{name} Break Burst");
            burstObject.layer = sphere.layer;
            burstObject.transform.position = sphere.transform.position;
            var particles = burstObject.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = 0.38f;
            main.startSpeed = 2.2f;
            main.startSize = 0.075f;
            main.startColor = baseColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.enabled = true;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var particleRenderer = burstObject.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.material = new Material(sphereMaterial);
            particles.Play();
            Destroy(burstObject, 0.8f);
        }

        private void OnDestroy()
        {
            if (sphere != null) Destroy(sphere);
            if (sphereMaterial != null) Destroy(sphereMaterial);
        }

        private static int GetCameraLayer(Camera camera)
        {
            if (camera == null) return 0;
            var mask = camera.cullingMask;
            for (var layer = 0; layer < 32; layer++)
                if ((mask & (1 << layer)) != 0) return layer;
            return 0;
        }
    }
}
