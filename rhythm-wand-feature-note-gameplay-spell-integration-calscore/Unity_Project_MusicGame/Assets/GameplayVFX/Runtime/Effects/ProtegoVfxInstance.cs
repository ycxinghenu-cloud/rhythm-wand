using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RhythmWand.GameplayVFX
{
    public sealed class ProtegoVfxInstance : SpellVfxInstance
    {
        private sealed class ShieldCrackSegmentVisual
        {
            public RawImage Image;
            public float RevealAt;
            public float OpacityScale;
        }

        private sealed class ShieldHitRippleVisual
        {
            public RectTransform Root;
            public RawImage Point;
            public RawImage[] Rings;
            public float StartTime;
            public float Duration;
            public float RingDelay;
            public float PointSize;
            public float MaxSize;
            public float Opacity;
            public ShieldCrackSegmentVisual[] CrackSegments;
            public float CrackOpacity;
        }

        private GameObject sourceGlow;
        private Material sourceGlowMaterial;
        private ParticleSystem whiteMotes;
        private VfxScreenVignette vignette;
        private bool impactSent;
        private float hitPulse;
        private GameObject hitRippleRoot;
        private readonly List<ShieldHitRippleVisual> hitRipples =
            new List<ShieldHitRippleVisual>();

        protected override void OnPlay()
        {
            EnsureCreated();
            DestroyVignette();
            DestroyHitRipples();
            impactSent = false;
            hitPulse = 0f;
            sourceGlow.SetActive(true);
            ConfigureWhiteMotes();
            whiteMotes.Play();

            var definition = (ProtegoVfxDefinition)Definition;
            vignette = VfxScreenVignette.Create(
                Request.playerScreenCanvas,
                Request.renderLayer,
                "Protego Soft Gray-White View",
                new Color(0.84f, 0.86f, 0.9f),
                definition.screenEdgeOpacity,
                definition.ellipseRadius,
                definition.clearViewThreshold,
                definition.fullEdgeThreshold);
        }

        protected override void OnTick(float deltaTime)
        {
            var definition = (ProtegoVfxDefinition)Definition;
            var grow = definition.growDuration * DurationScale;
            var sustain = definition.shieldDuration * DurationScale;
            var fade = definition.fadeDuration * DurationScale;
            hitPulse = Mathf.Max(0f, hitPulse - deltaTime * 2.8f);

            float alpha;
            if (StopRequested)
            {
                alpha = 1f - Mathf.Clamp01(StopElapsed / Mathf.Max(0.1f, fade));
            }
            else if (Elapsed < grow)
            {
                alpha = Mathf.SmoothStep(0f, 1f, Elapsed / Mathf.Max(0.01f, grow));
            }
            else if (Elapsed < grow + sustain)
            {
                alpha = 1f;
            }
            else
            {
                alpha = 1f - Mathf.Clamp01((Elapsed - grow - sustain) / Mathf.Max(0.1f, fade));
            }

            if (!impactSent && Elapsed >= grow)
            {
                impactSent = true;
                SignalImpact(Request.targetAnchor != null ? Request.targetAnchor.position : TargetPosition);
            }

            UpdateSourceGlow(definition, alpha);
            vignette?.SetAlpha(alpha * Mathf.Clamp01(RuntimeIntensity));
            UpdateHitRipples();

            var shieldFinished = (StopRequested && alpha <= 0f)
                                 || Elapsed >= grow + sustain + fade;
            if (shieldFinished)
            {
                whiteMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                // A late successful block should still be allowed to finish its
                // short screen ripple before this pooled shield is returned.
                if (hitRipples.Count == 0) Complete();
            }
        }

        public void PlayHit(Vector3 worldHitPosition, float strength)
        {
            var normalizedStrength = Mathf.Clamp01(strength);
            hitPulse = Mathf.Clamp01(Mathf.Max(hitPulse, normalizedStrength));
            if (Request.playerScreenCanvas == null) return;

            var definition = (ProtegoVfxDefinition)Definition;
            EnsureHitRippleRoot();
            var minCount = Mathf.Clamp(definition.hitPointMinCount, 1, 8);
            var maxCount = Mathf.Clamp(definition.hitPointMaxCount, minCount, 8);
            var count = Random.Range(minCount, maxCount + 1);
            var margin = Mathf.Clamp(definition.hitScreenMargin, 0f, 0.4f);

            for (var i = 0; i < count; i++)
            {
                var screenPosition = new Vector2(
                    Random.Range(margin, 1f - margin),
                    Random.Range(margin, 1f - margin));
                CreateHitRipple(
                    screenPosition,
                    Elapsed + i * Random.Range(0.025f, 0.07f),
                    definition,
                    normalizedStrength);
            }
        }

        private void EnsureHitRippleRoot()
        {
            if (hitRippleRoot != null) return;
            hitRippleRoot = new GameObject(
                "Protego Successful Block Screen Ripples",
                typeof(RectTransform));
            hitRippleRoot.transform.SetParent(Request.playerScreenCanvas.transform, false);
            hitRippleRoot.transform.SetAsLastSibling();
            var rect = (RectTransform)hitRippleRoot.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            VfxRuntimeUtility.SetLayerRecursively(hitRippleRoot, Request.renderLayer);
        }

        private void CreateHitRipple(
            Vector2 screenPosition,
            float startTime,
            ProtegoVfxDefinition definition,
            float strength)
        {
            var rootObject = new GameObject("Shield Block Point", typeof(RectTransform));
            rootObject.transform.SetParent(hitRippleRoot.transform, false);
            var root = (RectTransform)rootObject.transform;
            root.anchorMin = root.anchorMax = screenPosition;
            root.anchoredPosition = Vector2.zero;
            root.sizeDelta = Vector2.zero;

            var ringCount = Mathf.Clamp(definition.hitRippleRingCount, 2, 5);
            var rings = new RawImage[ringCount];
            for (var ringIndex = 0; ringIndex < ringCount; ringIndex++)
            {
                var ringObject = new GameObject(
                    $"Expanding White Ripple {ringIndex + 1}",
                    typeof(RectTransform),
                    typeof(RawImage));
                ringObject.transform.SetParent(root, false);
                var ringRect = (RectTransform)ringObject.transform;
                ringRect.anchorMin = ringRect.anchorMax = new Vector2(0.5f, 0.5f);
                ringRect.anchoredPosition = Vector2.zero;
                var ring = ringObject.GetComponent<RawImage>();
                ring.texture = VfxRuntimeUtility.GetSoftRingTextureForUi();
                ring.color = new Color(1f, 1f, 1f, 0f);
                ring.raycastTarget = false;
                rings[ringIndex] = ring;
            }

            var crackSegments = CreateSpiderwebCracks(root, definition, strength);

            var pointObject = new GameObject("White Impact Point", typeof(RectTransform), typeof(RawImage));
            pointObject.transform.SetParent(root, false);
            var pointRect = (RectTransform)pointObject.transform;
            pointRect.anchorMin = pointRect.anchorMax = new Vector2(0.5f, 0.5f);
            pointRect.anchoredPosition = Vector2.zero;
            var point = pointObject.GetComponent<RawImage>();
            point.texture = VfxRuntimeUtility.GetSoftDiscTextureForUi();
            point.color = new Color(1f, 1f, 1f, 0f);
            point.raycastTarget = false;
            VfxRuntimeUtility.SetLayerRecursively(rootObject, Request.renderLayer);

            var sizeVariation = Random.Range(0.84f, 1.16f);
            hitRipples.Add(new ShieldHitRippleVisual
            {
                Root = root,
                Point = point,
                Rings = rings,
                StartTime = startTime,
                Duration = Mathf.Max(0.1f, definition.hitRippleDuration)
                           * Random.Range(0.9f, 1.12f),
                RingDelay = definition.hitRippleRingDelay,
                PointSize = definition.hitPointSize * Mathf.Lerp(0.8f, 1.15f, strength),
                MaxSize = definition.hitRippleMaxSize
                          * Mathf.Lerp(0.72f, 1f, strength)
                          * sizeVariation,
                Opacity = definition.hitRippleOpacity * Mathf.Lerp(0.72f, 1f, strength),
                CrackSegments = crackSegments,
                CrackOpacity = definition.hitCrackOpacity * Mathf.Lerp(0.72f, 1f, strength)
            });
        }

        private ShieldCrackSegmentVisual[] CreateSpiderwebCracks(
            RectTransform parent,
            ProtegoVfxDefinition definition,
            float strength)
        {
            var branches = Mathf.Clamp(definition.hitCrackBranches, 5, 12);
            var pointsPerBranch = Mathf.Clamp(definition.hitCrackSegmentsPerBranch, 2, 4);
            var webRings = Mathf.Clamp(definition.hitCrackWebRings, 1, pointsPerBranch);
            var radius = definition.hitCrackRadius * Mathf.Lerp(0.78f, 1.08f, strength);
            var branchPoints = new Vector2[branches][];
            var visuals = new List<ShieldCrackSegmentVisual>(
                branches * (pointsPerBranch + webRings));

            for (var branch = 0; branch < branches; branch++)
            {
                branchPoints[branch] = new Vector2[pointsPerBranch + 1];
                var baseAngle = branch / (float)branches * Mathf.PI * 2f
                                + Random.Range(-0.13f, 0.13f);
                branchPoints[branch][0] = Vector2.zero;
                var angle = baseAngle;
                for (var segment = 1; segment <= pointsPerBranch; segment++)
                {
                    angle += Random.Range(-0.1f, 0.1f);
                    var distance = radius
                                   * segment / pointsPerBranch
                                   * Random.Range(0.9f, 1.08f);
                    var point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    branchPoints[branch][segment] = point;
                    visuals.Add(CreateCrackSegment(
                        parent,
                        $"Radial Crack {branch + 1}-{segment}",
                        branchPoints[branch][segment - 1],
                        point,
                        definition.hitCrackWidth * Random.Range(0.78f, 1.18f),
                        (segment - 1) * 0.075f,
                        segment == 1 ? 1f : 0.86f));
                }
            }

            // Broken polygonal links turn the radial fractures into a readable
            // spiderweb while retaining irregular gaps and lengths.
            for (var ring = 1; ring <= webRings; ring++)
            {
                var pointIndex = Mathf.Clamp(
                    Mathf.RoundToInt(ring / (float)webRings * pointsPerBranch),
                    1,
                    pointsPerBranch);
                for (var branch = 0; branch < branches; branch++)
                {
                    if (Random.value < 0.14f) continue;
                    var nextBranch = (branch + 1) % branches;
                    visuals.Add(CreateCrackSegment(
                        parent,
                        $"Web Link {ring}-{branch + 1}",
                        branchPoints[branch][pointIndex],
                        branchPoints[nextBranch][pointIndex],
                        definition.hitCrackWidth * Random.Range(0.58f, 0.86f),
                        0.2f + ring * 0.085f + branch * 0.004f,
                        0.72f));
                }
            }

            return visuals.ToArray();
        }

        private static ShieldCrackSegmentVisual CreateCrackSegment(
            RectTransform parent,
            string name,
            Vector2 start,
            Vector2 end,
            float width,
            float revealAt,
            float opacityScale)
        {
            var target = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            target.transform.SetParent(parent, false);
            var rect = (RectTransform)target.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            var delta = end - start;
            rect.anchoredPosition = (start + end) * 0.5f;
            rect.sizeDelta = new Vector2(delta.magnitude, Mathf.Max(0.5f, width));
            rect.localRotation = Quaternion.Euler(
                0f,
                0f,
                Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            var image = target.GetComponent<RawImage>();
            image.texture = Texture2D.whiteTexture;
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = false;
            return new ShieldCrackSegmentVisual
            {
                Image = image,
                RevealAt = revealAt,
                OpacityScale = opacityScale
            };
        }

        private void UpdateHitRipples()
        {
            for (var i = hitRipples.Count - 1; i >= 0; i--)
            {
                var visual = hitRipples[i];
                if (visual.Root == null)
                {
                    hitRipples.RemoveAt(i);
                    continue;
                }

                var age = Elapsed - visual.StartTime;
                if (age < 0f)
                {
                    visual.Root.gameObject.SetActive(false);
                    continue;
                }
                visual.Root.gameObject.SetActive(true);

                var progress = Mathf.Clamp01(age / visual.Duration);
                var pointPulse = 1f + Mathf.Sin(progress * Mathf.PI) * 0.38f;
                var pointAlpha = visual.Opacity
                                 * (1f - Mathf.SmoothStep(0.12f, 0.52f, progress));
                var pointSize = visual.PointSize * pointPulse;
                visual.Point.rectTransform.sizeDelta = Vector2.one * pointSize;
                visual.Point.color = new Color(1f, 1f, 1f, pointAlpha);

                if (visual.CrackSegments != null)
                {
                    var crackFade = 1f - Mathf.SmoothStep(0.58f, 1f, progress);
                    var crackPulse = 0.92f + Mathf.Sin(age * 31f) * 0.08f;
                    foreach (var crack in visual.CrackSegments)
                    {
                        if (crack?.Image == null) continue;
                        var reveal = Mathf.SmoothStep(
                            crack.RevealAt,
                            crack.RevealAt + 0.1f,
                            progress);
                        var alpha = visual.CrackOpacity
                                    * crack.OpacityScale
                                    * reveal
                                    * crackFade
                                    * crackPulse;
                        crack.Image.color = new Color(1f, 1f, 1f, alpha);
                    }
                }

                for (var ringIndex = 0; ringIndex < visual.Rings.Length; ringIndex++)
                {
                    var ring = visual.Rings[ringIndex];
                    if (ring == null) continue;
                    var ringAge = age - ringIndex * visual.RingDelay;
                    if (ringAge < 0f)
                    {
                        ring.color = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }

                    var ringProgress = Mathf.Clamp01(ringAge / visual.Duration);
                    var ringEased = 1f - (1f - ringProgress) * (1f - ringProgress);
                    var ringSize = Mathf.Lerp(
                        visual.PointSize * 1.4f,
                        visual.MaxSize,
                        ringEased);
                    ring.rectTransform.sizeDelta = Vector2.one * ringSize;
                    var layerOpacity = 1f - ringIndex * 0.1f;
                    var ringAlpha = visual.Opacity
                                    * layerOpacity
                                    * Mathf.SmoothStep(0f, 0.12f, ringProgress)
                                    * (1f - Mathf.SmoothStep(0.38f, 1f, ringProgress));
                    ring.color = new Color(1f, 1f, 1f, ringAlpha);
                }

                var totalDuration = visual.Duration
                                    + visual.RingDelay * (visual.Rings.Length - 1);
                if (age < totalDuration) continue;
                Destroy(visual.Root.gameObject);
                hitRipples.RemoveAt(i);
            }
        }

        private void DestroyHitRipples()
        {
            if (hitRippleRoot != null) Destroy(hitRippleRoot);
            hitRippleRoot = null;
            hitRipples.Clear();
        }

        private void UpdateSourceGlow(ProtegoVfxDefinition definition, float alpha)
        {
            var position = SourcePosition;
            sourceGlow.transform.position = position;
            whiteMotes.transform.position = position;
            FaceCamera(sourceGlow.transform);
            var pulse = 1f + Mathf.Sin(Elapsed * definition.pulseSpeed * Mathf.PI * 2f) * 0.055f;
            var hitBoost = 1f + hitPulse * 0.28f;
            sourceGlow.transform.localScale = Vector3.one
                                              * definition.sourceGlowSize
                                              * SizeScale
                                              * pulse
                                              * hitBoost;
            VfxRuntimeUtility.SetColor(
                sourceGlowMaterial,
                new Color(1f, 1f, 1f, alpha * Mathf.Lerp(0.58f, 0.86f, hitPulse)));
        }

        private void ConfigureWhiteMotes()
        {
            whiteMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = whiteMotes.main;
            main.loop = true;
            main.duration = 0.8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.32f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.92f, 0.95f, 1f, 0.55f),
                Color.white);
            var emission = whiteMotes.emission;
            emission.enabled = true;
            emission.rateOverTime = 18f * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = whiteMotes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f * SizeScale;
            shape.radiusThickness = 1f;
        }

        private void EnsureCreated()
        {
            if (sourceGlow != null) return;
            sourceGlowMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 2.35f);
            sourceGlow = VfxRuntimeUtility.CreatePrimitiveWithoutCollider(
                PrimitiveType.Quad,
                "Protego Pure White Source Glow",
                transform);
            sourceGlow.GetComponent<Renderer>().sharedMaterial = sourceGlowMaterial;
            sourceGlow.SetActive(false);
            whiteMotes = VfxRuntimeUtility.CreateParticleSystem(
                transform,
                "Protego White Motes",
                sourceGlowMaterial,
                96);
        }

        private void FaceCamera(Transform target)
        {
            if (Request.playerCamera != null)
                target.rotation = Request.playerCamera.transform.rotation;
        }

        private void DestroyVignette()
        {
            vignette?.Destroy();
            vignette = null;
        }

        protected override void OnReturnedToPool()
        {
            if (sourceGlow != null) sourceGlow.SetActive(false);
            whiteMotes?.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            DestroyVignette();
            DestroyHitRipples();
        }
    }
}
