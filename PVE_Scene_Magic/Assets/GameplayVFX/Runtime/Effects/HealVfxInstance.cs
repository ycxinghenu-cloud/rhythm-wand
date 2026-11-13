using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RhythmWand.GameplayVFX
{
    public sealed class HealVfxInstance : SpellVfxInstance
    {
        private sealed class UiCrossVisual
        {
            public RectTransform Root;
            public float BaseX;
            public float Phase;
            public float Speed;
            public float Sway;
            public float BaseScale;
        }

        private sealed class UiMoteVisual
        {
            public RectTransform Root;
            public RawImage Image;
            public float BaseX;
            public float Phase;
            public float Speed;
            public float Sway;
            public float BaseScale;
        }

        private Material healMaterial;
        private ParticleSystem motes;
        private readonly List<UiCrossVisual> uiCrosses = new List<UiCrossVisual>();
        private readonly List<UiMoteVisual> uiBottomMotes = new List<UiMoteVisual>();
        private GameObject screenCrossRoot;
        private CanvasGroup screenCrossGroup;
        private VfxScreenVignette vignette;
        private bool impactSent;

        protected override void OnPlay()
        {
            EnsureCreated();
            DestroyScreenEffects();
            impactSent = false;
            transform.position = TargetPosition;
            VfxRuntimeUtility.SetColor(healMaterial, EffectColor);
            ConfigureMotes();
            if (Request.playerScreenCanvas == null)
                motes.Play();
            else
                motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CreateScreenEffects();
        }

        protected override void OnTick(float deltaTime)
        {
            var definition = (HealVfxDefinition)Definition;
            var duration = definition.healDuration * DurationScale;
            var fade = definition.fadeDuration * DurationScale;
            transform.position = Request.targetAnchor != null ? Request.targetAnchor.position : TargetPosition;
            motes.transform.position = transform.position;

            if (!impactSent && Elapsed >= 0.18f * DurationScale)
            {
                impactSent = true;
                SignalImpact(transform.position);
            }

            var fadeValue = 1f;
            if (StopRequested)
                fadeValue = 1f - Mathf.Clamp01(StopElapsed / Mathf.Max(0.1f, fade));
            else if (Elapsed > duration)
                fadeValue = 1f - Mathf.Clamp01((Elapsed - duration) / Mathf.Max(0.1f, fade));

            var screenAlpha = fadeValue * Mathf.Clamp01(RuntimeIntensity);
            vignette?.SetAlpha(screenAlpha);
            if (screenCrossGroup != null) screenCrossGroup.alpha = screenAlpha;
            UpdateScreenCrosses(definition);
            UpdateBottomMotes(definition);

            if ((StopRequested && fadeValue <= 0f) || Elapsed >= duration + fade)
            {
                motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Complete();
            }
        }

        private void ConfigureMotes()
        {
            var definition = (HealVfxDefinition)Definition;
            motes.transform.position = TargetPosition;
            motes.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = motes.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f * SizeScale, 0.085f * SizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(EffectColor.r, EffectColor.g, EffectColor.b, 0.52f),
                new Color(0.7f, 1f, 0.78f, 0.72f));
            var emission = motes.emission;
            emission.enabled = true;
            emission.rateOverTime = definition.moteRate * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = motes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = definition.radius * SizeScale;
            shape.radiusThickness = 1f;
        }

        private void CreateScreenEffects()
        {
            if (Request.playerScreenCanvas == null) return;
            var definition = (HealVfxDefinition)Definition;
            vignette = VfxScreenVignette.Create(
                Request.playerScreenCanvas,
                Request.renderLayer,
                "Heal Soft Green View",
                new Color(0.58f, 1f, 0.68f),
                definition.screenEdgeOpacity,
                definition.ellipseRadius,
                definition.clearViewThreshold,
                definition.fullEdgeThreshold);

            screenCrossRoot = new GameObject(
                "Healing Screen Crosses And Bottom Motes",
                typeof(RectTransform),
                typeof(CanvasGroup));
            screenCrossRoot.transform.SetParent(Request.playerScreenCanvas.transform, false);
            screenCrossRoot.transform.SetAsLastSibling();
            var root = (RectTransform)screenCrossRoot.transform;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            screenCrossGroup = screenCrossRoot.GetComponent<CanvasGroup>();
            screenCrossGroup.alpha = 0f;
            screenCrossGroup.blocksRaycasts = false;
            screenCrossGroup.interactable = false;

            uiCrosses.Clear();
            var count = Mathf.Max(6, definition.screenCrossCount);
            for (var i = 0; i < count; i++)
                uiCrosses.Add(CreateUiCross(root, i));

            uiBottomMotes.Clear();
            var moteCount = Mathf.Max(12, definition.bottomMoteCount);
            for (var i = 0; i < moteCount; i++)
                uiBottomMotes.Add(CreateBottomMote(root, i, moteCount));
            VfxRuntimeUtility.SetLayerRecursively(screenCrossRoot, Request.renderLayer);
        }

        private UiMoteVisual CreateBottomMote(RectTransform parent, int index, int count)
        {
            var spacing = 1f / Mathf.Max(1, count);
            var jitter = (Hash01(index * 43.17f + 6.3f) - 0.5f) * spacing * 0.72f;
            var x = Mathf.Clamp01((index + 0.5f) * spacing + jitter);
            var phase = Hash01(index * 27.91f + 3.7f);
            var speed = Mathf.Lerp(0.18f, 0.32f, Hash01(index * 68.13f + 4.2f));
            var sway = Mathf.Lerp(0.002f, 0.012f, Hash01(index * 14.53f + 8.6f));
            var baseScale = Mathf.Lerp(5f, 12f, Hash01(index * 83.71f + 1.9f));

            var moteObject = new GameObject(
                $"Bottom Healing Mote {index + 1}",
                typeof(RectTransform),
                typeof(RawImage));
            moteObject.transform.SetParent(parent, false);
            var rect = (RectTransform)moteObject.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(x, 0f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.one * baseScale;

            var image = moteObject.GetComponent<RawImage>();
            image.texture = VfxRuntimeUtility.GetSoftDiscTextureForUi();
            image.color = new Color(0.38f, 1f, 0.52f, 0f);
            image.raycastTarget = false;
            return new UiMoteVisual
            {
                Root = rect,
                Image = image,
                BaseX = x,
                Phase = phase,
                Speed = speed,
                Sway = sway,
                BaseScale = baseScale
            };
        }

        private UiCrossVisual CreateUiCross(RectTransform parent, int index)
        {
            var x = Mathf.Lerp(0.07f, 0.93f, Hash01(index * 12.9898f + 1.23f));
            var phase = Hash01(index * 78.233f + 9.17f);
            var speed = Mathf.Lerp(0.045f, 0.095f, Hash01(index * 31.416f + 2.7f));
            var sway = Mathf.Lerp(0.008f, 0.026f, Hash01(index * 51.73f + 5.4f));
            var baseScale = Mathf.Lerp(0.55f, 0.95f, Hash01(index * 91.11f + 7.8f));

            var crossObject = new GameObject($"Screen Healing Cross {index + 1}", typeof(RectTransform));
            crossObject.transform.SetParent(parent, false);
            var rect = (RectTransform)crossObject.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(x, phase);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(38f, 38f);

            var color = new Color(0.36f, 1f, 0.52f, 0f);
            CreateCrossBar(rect, "Vertical", new Vector2(9f, 34f), color);
            CreateCrossBar(rect, "Horizontal", new Vector2(30f, 9f), color);
            return new UiCrossVisual
            {
                Root = rect,
                BaseX = x,
                Phase = phase,
                Speed = speed,
                Sway = sway,
                BaseScale = baseScale
            };
        }

        private void UpdateScreenCrosses(HealVfxDefinition definition)
        {
            for (var i = 0; i < uiCrosses.Count; i++)
            {
                var cross = uiCrosses[i];
                if (cross.Root == null) continue;
                var y = Mathf.Repeat(cross.Phase + Elapsed * cross.Speed, 1.18f) - 0.09f;
                var x = cross.BaseX + Mathf.Sin(Elapsed * 0.72f + i * 2.17f) * cross.Sway;
                cross.Root.anchorMin = cross.Root.anchorMax = new Vector2(x, y);
                cross.Root.anchoredPosition = Vector2.zero;
                var gentlePulse = 0.92f + Mathf.Sin(Elapsed * 1.15f + i * 1.37f) * 0.08f;
                cross.Root.localScale = Vector3.one * cross.BaseScale * gentlePulse;

                var bottomFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.04f, 0.14f, y));
                var topFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1.04f, y));
                var alpha = definition.screenCrossOpacity * bottomFade * topFade;
                foreach (var image in cross.Root.GetComponentsInChildren<Image>())
                    image.color = new Color(0.32f, 1f, 0.48f, alpha);
            }
        }

        private void UpdateBottomMotes(HealVfxDefinition definition)
        {
            for (var i = 0; i < uiBottomMotes.Count; i++)
            {
                var mote = uiBottomMotes[i];
                if (mote.Root == null || mote.Image == null) continue;
                var progress = Mathf.Repeat(mote.Phase + Elapsed * mote.Speed, 1f);
                var x = mote.BaseX + Mathf.Sin(Elapsed * 0.8f + i * 1.73f) * mote.Sway;
                var y = progress * definition.bottomMoteHeight;
                mote.Root.anchorMin = mote.Root.anchorMax = new Vector2(x, y);
                mote.Root.anchoredPosition = Vector2.zero;

                var pulse = 0.82f + Mathf.Sin(Elapsed * 2.1f + i * 0.91f) * 0.18f;
                var size = mote.BaseScale * pulse;
                mote.Root.sizeDelta = Vector2.one * size;
                var riseFade = Mathf.Sin(progress * Mathf.PI);
                var alpha = definition.bottomMoteOpacity * riseFade * riseFade;
                mote.Image.color = new Color(0.34f, 1f, 0.5f, alpha);
            }
        }

        private static void CreateCrossBar(RectTransform parent, string name, Vector2 size, Color color)
        {
            var target = new GameObject(name, typeof(RectTransform), typeof(Image));
            target.transform.SetParent(parent, false);
            var rect = (RectTransform)target.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            var image = target.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static float Hash01(float value)
        {
            return Mathf.Repeat(Mathf.Sin(value) * 43758.5453f, 1f);
        }

        private void EnsureCreated()
        {
            if (motes != null) return;
            healMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 1.35f);
            motes = VfxRuntimeUtility.CreateParticleSystem(transform, "Healing Motes", healMaterial, 384);
        }

        private void DestroyScreenEffects()
        {
            vignette?.Destroy();
            vignette = null;
            if (screenCrossRoot != null) Destroy(screenCrossRoot);
            screenCrossRoot = null;
            screenCrossGroup = null;
            uiCrosses.Clear();
            uiBottomMotes.Clear();
        }

        protected override void OnReturnedToPool()
        {
            motes?.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            DestroyScreenEffects();
        }
    }
}
