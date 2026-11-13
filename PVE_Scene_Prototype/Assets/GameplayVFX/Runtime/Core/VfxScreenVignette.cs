using UnityEngine;
using UnityEngine.UI;

namespace RhythmWand.GameplayVFX
{
    internal sealed class VfxScreenVignette
    {
        private readonly GameObject root;
        private readonly CanvasGroup canvasGroup;
        private readonly Material material;

        private VfxScreenVignette(GameObject root, CanvasGroup canvasGroup, Material material)
        {
            this.root = root;
            this.canvasGroup = canvasGroup;
            this.material = material;
        }

        public static VfxScreenVignette Create(
            Canvas parentCanvas,
            int renderLayer,
            string name,
            Color edgeColor,
            float edgeOpacity,
            Vector2 ellipseRadius,
            float innerThreshold,
            float outerThreshold)
        {
            if (parentCanvas == null) return null;

            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            root.transform.SetParent(parentCanvas.transform, false);
            root.transform.SetAsLastSibling();
            var rect = (RectTransform)root.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var group = root.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;
            group.ignoreParentGroups = false;

            var shader = Shader.Find("PVE/CombatVFX/ScreenEllipseVignette")
                         ?? Shader.Find("UI/Default");
            var material = new Material(shader)
            {
                name = name + " Material",
                hideFlags = HideFlags.HideAndDontSave
            };
            if (material.HasProperty("_Tint"))
                material.SetColor("_Tint", new Color(edgeColor.r, edgeColor.g, edgeColor.b, edgeOpacity));
            if (material.HasProperty("_Ellipse")) material.SetVector("_Ellipse", ellipseRadius);
            if (material.HasProperty("_Inner")) material.SetFloat("_Inner", innerThreshold);
            if (material.HasProperty("_Outer")) material.SetFloat("_Outer", outerThreshold);

            var image = root.GetComponent<Image>();
            image.color = Color.white;
            image.material = material;
            image.raycastTarget = false;
            VfxRuntimeUtility.SetLayerRecursively(root, renderLayer);
            return new VfxScreenVignette(root, group, material);
        }

        public void SetAlpha(float alpha)
        {
            if (canvasGroup != null) canvasGroup.alpha = Mathf.Clamp01(alpha);
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root);
            if (material != null) Object.Destroy(material);
        }
    }
}
