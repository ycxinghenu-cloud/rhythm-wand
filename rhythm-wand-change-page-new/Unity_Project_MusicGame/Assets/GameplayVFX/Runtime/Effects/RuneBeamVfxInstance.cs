using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    public sealed class RuneBeamVfxInstance : SpellVfxInstance
    {
        // All impact visuals are runtime-owned; gameplay continues to call the
        // same handle-based burst interface regardless of their presentation.
        private const int RingSegments = 64;
        private const int MaxScarPaths = 7;

        private GameObject chargeGlow;
        private GameObject projectileAura;
        private GameObject projectileGlow;
        private GameObject projectileCore;
        private TrailRenderer glowTrail;
        private TrailRenderer coreTrail;
        private LineRenderer impactRing;
        private LineRenderer[] impactScarGlowLines;
        private LineRenderer[] impactScarCoreLines;
        private Vector2[][] impactScarPaths;
        private int activeScarPathCount;
        private ParticleSystem chargeMotes;
        private ParticleSystem travelSparks;
        private ParticleSystem impactBurst;

        private Material glowMaterial;
        private Material auraMaterial;
        private Material coreMaterial;
        private Material impactMaterial;
        private Material ringMaterial;
        private Material impactScarGlowMaterial;
        private Material impactScarCoreMaterial;

        private bool launched;
        private bool impacted;
        private Vector3 impactPosition;
        private Color tierColor;
        private Color impactRingColor;

        protected override void OnPlay()
        {
            EnsureCreated();
            launched = false;
            impacted = false;
            impactPosition = TargetPosition;
            tierColor = Request.overrideColor ? Request.color : ResolveTierColor(Request.burstDamageTier);
            impactRingColor = ResolveImpactRingColor(Request.burstDamageTier, tierColor, Request.overrideColor);
            ResetVisuals();
            ApplyColors();
            ConfigureChargeMotes();
            chargeGlow.SetActive(true);
            chargeMotes.Play();
        }

        protected override void OnTick(float deltaTime)
        {
            var definition = (RuneBeamVfxDefinition)Definition;
            var charge = definition.chargeDuration * DurationScale;
            var travel = definition.travelDuration * DurationScale;
            var linger = definition.lingerDuration * DurationScale;

            if (StopRequested)
            {
                var stopAlpha = 1f - Mathf.Clamp01(StopElapsed / 0.18f);
                FadeImpact(stopAlpha);
                if (StopElapsed >= 0.18f) Complete();
                return;
            }

            if (Elapsed < charge)
            {
                UpdateCharge(definition, Elapsed / Mathf.Max(0.01f, charge));
                return;
            }

            if (!launched) Launch(definition);
            var travelProgress = Mathf.Clamp01((Elapsed - charge) / Mathf.Max(0.01f, travel));
            if (!impacted)
            {
                UpdateProjectile(definition, travelProgress);
                if (travelProgress >= 1f) PlayImpact(definition);
            }

            if (impacted)
            {
                var impactTime = Elapsed - charge - travel;
                UpdateImpact(definition, impactTime);
                var alpha = 1f - Mathf.Clamp01(impactTime / Mathf.Max(0.01f, linger));
                FadeImpact(alpha);
                if (impactTime >= linger) Complete();
            }
        }

        private void UpdateCharge(RuneBeamVfxDefinition definition, float progress)
        {
            var position = SourcePosition;
            chargeGlow.transform.position = position;
            chargeMotes.transform.position = position;
            FaceCamera(chargeGlow.transform);
            var pulse = 1f + Mathf.Sin(Elapsed * 42f) * 0.11f;
            chargeGlow.transform.localScale = Vector3.one
                                              * definition.projectileSize
                                              * SizeScale
                                              * Mathf.Lerp(0.35f, 1.15f, progress)
                                              * pulse;
        }

        private void Launch(RuneBeamVfxDefinition definition)
        {
            launched = true;
            chargeGlow.SetActive(false);
            chargeMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            // Prime every line carrier at the current source before enabling
            // emission. This prevents pooled positions from creating a stray
            // first segment when a spell is fired again.
            projectileAura.transform.position = SourcePosition;
            projectileGlow.transform.position = SourcePosition;
            projectileCore.transform.position = SourcePosition;
            projectileAura.SetActive(true);
            projectileGlow.SetActive(true);
            projectileCore.SetActive(true);
            glowTrail.Clear();
            coreTrail.Clear();
            glowTrail.startWidth = definition.glowTrailWidth * SizeScale;
            glowTrail.endWidth = 0f;
            coreTrail.startWidth = definition.coreTrailWidth * SizeScale;
            coreTrail.endWidth = 0f;
            glowTrail.time = definition.trailDuration * DurationScale;
            coreTrail.time = definition.trailDuration * 0.82f * DurationScale;
            glowTrail.emitting = true;
            coreTrail.emitting = true;
            ConfigureTravelSparks();
            travelSparks.Play();
        }

        private void UpdateProjectile(RuneBeamVfxDefinition definition, float progress)
        {
            impactPosition = TargetPosition;
            var start = SourcePosition;
            var up = Request.playerCamera != null ? Request.playerCamera.transform.up : Vector3.up;
            var right = Request.playerCamera != null ? Request.playerCamera.transform.right : Vector3.right;
            var inverse = 1f - progress;

            // A smooth bump has zero slope at both ends. Unlike the previous
            // quadratic Bezier, the projectile now leaves the source straight,
            // so a wide TrailRenderer cannot fold into a hook at launch.
            var arcEnvelope = 8f * progress * progress * inverse * inverse;
            var arcDerivative = 16f * progress * inverse * (1f - 2f * progress);
            var position = Vector3.Lerp(start, impactPosition, progress)
                           + up * definition.arcHeight * SizeScale * arcEnvelope;
            var direction = impactPosition - start
                            + up * definition.arcHeight * SizeScale * arcDerivative;

            // Lateral motion also fades in with zero slope, keeping both ends
            // straight while preserving a subtle magical movement in mid-flight.
            var swayEnvelope = 16f * progress * progress * inverse * inverse;
            var swayDerivative = 32f * progress * inverse * (1f - 2f * progress);
            var swayPhase = progress * Mathf.PI * 2f + Elapsed * 19f;
            const float swayAmplitude = 0.018f;
            var sway = Mathf.Sin(swayPhase) * swayAmplitude * SizeScale * swayEnvelope;
            var swaySlope = swayAmplitude
                            * SizeScale
                            * (Mathf.Cos(swayPhase) * Mathf.PI * 2f * swayEnvelope
                               + Mathf.Sin(swayPhase) * swayDerivative);
            position += right * sway;
            direction += right * swaySlope;

            projectileAura.transform.position = position;
            projectileGlow.transform.position = position;
            projectileCore.transform.position = position;
            travelSparks.transform.position = position;
            AlignBolt(projectileAura.transform, direction);
            AlignBolt(projectileGlow.transform, direction);
            AlignBolt(projectileCore.transform, direction);
            var pulse = 1f + Mathf.Sin(Elapsed * 46f) * 0.09f;
            projectileAura.transform.localScale = new Vector3(
                definition.boltLength * 1.28f * SizeScale,
                definition.glowTrailWidth * definition.auraWidthMultiplier * SizeScale * pulse,
                1f);
            projectileGlow.transform.localScale = new Vector3(
                definition.boltLength * 1.18f * SizeScale,
                definition.glowTrailWidth * 1.35f * SizeScale * pulse,
                1f);
            projectileCore.transform.localScale = new Vector3(
                definition.boltLength * 0.92f * SizeScale,
                definition.coreTrailWidth * 1.55f * SizeScale * pulse,
                1f);

        }

        private void PlayImpact(RuneBeamVfxDefinition definition)
        {
            impacted = true;
            impactPosition = TargetPosition;
            glowTrail.emitting = false;
            coreTrail.emitting = false;
            projectileAura.SetActive(false);
            projectileGlow.SetActive(false);
            projectileCore.SetActive(false);
            travelSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            BuildImpactScar(definition);
            impactRing.enabled = true;
            ConfigureImpactBurst(definition);
            impactBurst.Play();
            SignalImpact(impactPosition);
        }

        private void UpdateImpact(RuneBeamVfxDefinition definition, float impactTime)
        {
            impactPosition = TargetPosition;
            UpdateImpactScar(definition, impactTime);

            var ringProgress = Mathf.Clamp01(impactTime / 0.42f);
            if (ringProgress < 1f)
            {
                impactRing.enabled = true;
                var radius = Mathf.Lerp(0.06f, definition.shockwaveSize, 1f - Mathf.Pow(1f - ringProgress, 3f));
                UpdateRing(radius * SizeScale, ringProgress);
            }
            else
            {
                impactRing.enabled = false;
            }
        }

        private void FadeImpact(float alpha)
        {
            if (StopRequested) SetImpactScarAlpha(alpha);
            if (impactRing != null)
            {
                var color = impactRingColor;
                color.a = alpha * 0.82f;
                impactRing.startColor = impactRing.endColor = color;
            }
        }

        private void UpdateRing(float radius, float progress)
        {
            var right = Request.playerCamera != null ? Request.playerCamera.transform.right : Vector3.right;
            var up = Request.playerCamera != null ? Request.playerCamera.transform.up : Vector3.up;
            for (var i = 0; i < RingSegments; i++)
            {
                var angle = i / (float)RingSegments * Mathf.PI * 2f;
                impactRing.SetPosition(
                    i,
                    impactPosition + right * Mathf.Cos(angle) * radius + up * Mathf.Sin(angle) * radius);
            }
            impactRing.widthMultiplier = Mathf.Lerp(0.085f, 0.012f, progress) * SizeScale;
            var color = impactRingColor;
            color.a = (1f - progress) * 0.82f;
            impactRing.startColor = impactRing.endColor = color;
        }

        private void BuildImpactScar(RuneBeamVfxDefinition definition)
        {
            EnsureImpactScarCreated(definition);
            var branchCount = Mathf.Clamp(definition.impactScarBranches, 2, MaxScarPaths - 1);
            activeScarPathCount = branchCount + 1;
            impactScarPaths = new Vector2[activeScarPathCount][];

            const int mainPointCount = 8;
            var mainPath = new Vector2[mainPointCount];
            var angle = Random.Range(68f, 112f) * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var perpendicular = new Vector2(-direction.y, direction.x);
            for (var i = 0; i < mainPointCount; i++)
            {
                var progress = i / (float)(mainPointCount - 1);
                var centerWeight = Mathf.Sin(progress * Mathf.PI);
                var jitter = Random.Range(-definition.impactScarJitter, definition.impactScarJitter)
                             * centerWeight;
                mainPath[i] = direction * (progress - 0.5f) + perpendicular * jitter;
            }
            impactScarPaths[0] = mainPath;

            for (var branch = 0; branch < branchCount; branch++)
            {
                var mainIndex = Mathf.Clamp(
                    Mathf.RoundToInt(Mathf.Lerp(1f, mainPointCount - 2f, (branch + 1f) / (branchCount + 1f))),
                    1,
                    mainPointCount - 2);
                var side = branch % 2 == 0 ? -1f : 1f;
                var branchDirection = RotateVector(
                    direction,
                    side * Random.Range(38f, 72f));
                var branchLength = Random.Range(0.22f, 0.43f);
                const int branchPointCount = 4;
                var branchPath = new Vector2[branchPointCount];
                branchPath[0] = mainPath[mainIndex];
                for (var point = 1; point < branchPointCount; point++)
                {
                    var progress = point / (float)(branchPointCount - 1);
                    var branchPerpendicular = new Vector2(-branchDirection.y, branchDirection.x);
                    var jitter = Random.Range(-0.055f, 0.055f) * Mathf.Sin(progress * Mathf.PI);
                    branchPath[point] = branchPath[0]
                                        + branchDirection * branchLength * progress
                                        + branchPerpendicular * jitter;
                }
                impactScarPaths[branch + 1] = branchPath;
            }

            for (var i = 0; i < MaxScarPaths; i++)
            {
                var active = i < activeScarPathCount;
                impactScarGlowLines[i].enabled = active;
                impactScarCoreLines[i].enabled = active;
                if (!active) continue;
                impactScarGlowLines[i].positionCount = impactScarPaths[i].Length;
                impactScarCoreLines[i].positionCount = impactScarPaths[i].Length;
            }
            UpdateImpactScar(definition, 0f);
        }

        private void UpdateImpactScar(RuneBeamVfxDefinition definition, float impactTime)
        {
            if (impactScarPaths == null || activeScarPathCount <= 0) return;
            var right = Request.playerCamera != null ? Request.playerCamera.transform.right : Vector3.right;
            var up = Request.playerCamera != null ? Request.playerCamera.transform.up : Vector3.up;
            var towardCamera = Request.playerCamera != null
                ? -Request.playerCamera.transform.forward * 0.012f
                : Vector3.back * 0.012f;
            var reveal = Mathf.Clamp01(
                impactTime / Mathf.Max(0.01f, definition.impactScarRevealDuration * DurationScale));
            var linger = Mathf.Max(0.01f, definition.lingerDuration * DurationScale);
            var normalizedTime = Mathf.Clamp01(impactTime / linger);
            var fade = 1f - Mathf.SmoothStep(0.5f, 1f, normalizedTime);
            var flicker = 0.9f + Mathf.Sin(impactTime * 63f) * 0.1f;
            var scale = definition.impactScarLength * SizeScale;

            for (var pathIndex = 0; pathIndex < activeScarPathCount; pathIndex++)
            {
                var path = impactScarPaths[pathIndex];
                var visiblePoint = reveal * (path.Length - 1);
                var completedIndex = Mathf.Clamp(Mathf.FloorToInt(visiblePoint), 0, path.Length - 1);
                var nextIndex = Mathf.Min(completedIndex + 1, path.Length - 1);
                var tip = Vector2.Lerp(path[completedIndex], path[nextIndex], visiblePoint - completedIndex);
                for (var point = 0; point < path.Length; point++)
                {
                    var local = point <= completedIndex ? path[point] : tip;
                    var world = impactPosition
                                + right * local.x * scale
                                + up * local.y * scale
                                + towardCamera;
                    impactScarGlowLines[pathIndex].SetPosition(point, world);
                    impactScarCoreLines[pathIndex].SetPosition(point, world);
                }

                var branchScale = pathIndex == 0 ? 1f : 0.72f;
                impactScarGlowLines[pathIndex].widthMultiplier =
                    definition.impactScarWidth * 2.15f * branchScale * SizeScale * flicker;
                impactScarCoreLines[pathIndex].widthMultiplier =
                    definition.impactScarWidth * 0.52f * branchScale * SizeScale;
            }
            SetImpactScarAlpha(fade * Mathf.SmoothStep(0f, 0.18f, reveal));
        }

        private void SetImpactScarAlpha(float alpha)
        {
            if (impactScarGlowLines == null || impactScarCoreLines == null) return;
            var glowColor = tierColor;
            glowColor.a = Mathf.Clamp01(alpha) * 0.58f;
            var coreColor = Color.Lerp(tierColor, Color.white, 0.32f);
            coreColor.a = Mathf.Clamp01(alpha) * 0.98f;
            for (var i = 0; i < activeScarPathCount; i++)
            {
                impactScarGlowLines[i].startColor = impactScarGlowLines[i].endColor = glowColor;
                impactScarCoreLines[i].startColor = impactScarCoreLines[i].endColor = coreColor;
            }
        }

        private static Vector2 RotateVector(Vector2 value, float degrees)
        {
            var radians = degrees * Mathf.Deg2Rad;
            var cosine = Mathf.Cos(radians);
            var sine = Mathf.Sin(radians);
            return new Vector2(
                value.x * cosine - value.y * sine,
                value.x * sine + value.y * cosine);
        }

        private void ConfigureChargeMotes()
        {
            chargeMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = chargeMotes.main;
            main.loop = true;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.05f);
            main.startColor = new ParticleSystem.MinMaxGradient(tierColor, Color.white);
            var emission = chargeMotes.emission;
            emission.enabled = true;
            emission.rateOverTime = 24f * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = chargeMotes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.24f * SizeScale;
        }

        private void ConfigureTravelSparks()
        {
            travelSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = travelSparks.main;
            main.loop = true;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.045f);
            main.startColor = new ParticleSystem.MinMaxGradient(tierColor, Color.white);
            var emission = travelSparks.emission;
            emission.enabled = true;
            emission.rateOverTime = 38f * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = travelSparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.09f * SizeScale;
        }

        private void ConfigureImpactBurst(RuneBeamVfxDefinition definition)
        {
            impactBurst.transform.position = impactPosition;
            impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            VfxRuntimeUtility.ConfigureBurst(
                impactBurst,
                tierColor,
                Mathf.RoundToInt(48f * RuntimeIntensity),
                0.52f,
                2.6f * RuntimeIntensity,
                definition.impactSize * 0.2f * SizeScale);
        }

        private void ApplyColors()
        {
            var definition = (RuneBeamVfxDefinition)Definition;
            VfxRuntimeUtility.SetColor(
                auraMaterial,
                new Color(tierColor.r, tierColor.g, tierColor.b, definition.auraOpacity));
            VfxRuntimeUtility.SetColor(glowMaterial, new Color(tierColor.r, tierColor.g, tierColor.b, 0.78f));
            VfxRuntimeUtility.SetColor(coreMaterial, Color.white);
            // Every tier uses the same white-hot impact core. The ring and burst
            // retain the tier color so only the damage color changes, not the
            // perceived construction of the hit effect.
            VfxRuntimeUtility.SetColor(impactMaterial, Color.white);
            VfxRuntimeUtility.SetColor(ringMaterial, impactRingColor);
            VfxRuntimeUtility.SetColor(impactScarGlowMaterial, Color.white);
            VfxRuntimeUtility.SetColor(impactScarCoreMaterial, Color.white);
            glowTrail.startColor = new Color(tierColor.r, tierColor.g, tierColor.b, 0.9f);
            glowTrail.endColor = new Color(tierColor.r, tierColor.g, tierColor.b, 0f);
            var coreColor = Color.white;
            coreTrail.startColor = coreColor;
            coreTrail.endColor = new Color(coreColor.r, coreColor.g, coreColor.b, 0f);
        }

        private void EnsureCreated()
        {
            var definition = (RuneBeamVfxDefinition)Definition;
            if (projectileCore != null)
            {
                EnsureImpactScarCreated(definition);
                return;
            }
            auraMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 1.25f);
            glowMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 2.2f);
            coreMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 3.8f);
            impactMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 3.35f);
            ringMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 2.5f);

            chargeGlow = CreateQuad("Burst Charge Glow", glowMaterial, 108);
            projectileAura = CreateQuad("Burst Laser Outer Aura", auraMaterial, 109);
            projectileGlow = CreateQuad("Burst Laser Glow", glowMaterial, 111);
            projectileCore = CreateQuad("Burst Laser Core", coreMaterial, 113);

            // The moving quads use a soft circular texture. At large beam widths
            // those surfaces read as a bright blob at the front of the spell.
            // Keep the objects active for their TrailRenderers, but hide the
            // quad surfaces so the projectile is formed only by clean lines.
            DisableQuadSurface(projectileAura);
            DisableQuadSurface(projectileGlow);
            DisableQuadSurface(projectileCore);
            glowTrail = projectileGlow.AddComponent<TrailRenderer>();
            ConfigureTrail(glowTrail, glowMaterial, 110);
            coreTrail = projectileCore.AddComponent<TrailRenderer>();
            ConfigureTrail(coreTrail, coreMaterial, 112);

            var ringObject = new GameObject("Burst Impact Front Shockwave");
            ringObject.transform.SetParent(transform, false);
            impactRing = ringObject.AddComponent<LineRenderer>();
            impactRing.useWorldSpace = true;
            impactRing.loop = true;
            impactRing.positionCount = RingSegments;
            impactRing.alignment = LineAlignment.View;
            impactRing.numCapVertices = 4;
            impactRing.numCornerVertices = 3;
            impactRing.sharedMaterial = ringMaterial;
            impactRing.sortingOrder = definition.impactSortingOrder + 1;
            impactRing.enabled = false;
            EnsureImpactScarCreated(definition);

            chargeMotes = VfxRuntimeUtility.CreateParticleSystem(transform, "Burst Charge Motes", glowMaterial, 96);
            travelSparks = VfxRuntimeUtility.CreateParticleSystem(transform, "Burst Travel Sparks", glowMaterial, 160);
            impactBurst = VfxRuntimeUtility.CreateParticleSystem(transform, "Burst Impact Front Explosion", impactMaterial, 192);
            chargeMotes.GetComponent<ParticleSystemRenderer>().sortingOrder = 109;
            travelSparks.GetComponent<ParticleSystemRenderer>().sortingOrder = 114;
            impactBurst.GetComponent<ParticleSystemRenderer>().sortingOrder = definition.impactSortingOrder + 4;
        }

        private void EnsureImpactScarCreated(RuneBeamVfxDefinition definition)
        {
            var legacyFlash = transform.Find("Burst Impact Front Flash");
            if (legacyFlash != null) legacyFlash.gameObject.SetActive(false);

            if (impactScarGlowMaterial == null)
                impactScarGlowMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 2.7f);
            if (impactScarCoreMaterial == null)
                impactScarCoreMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 4.15f);
            if (impactScarGlowLines != null && impactScarCoreLines != null) return;

            impactScarGlowLines = new LineRenderer[MaxScarPaths];
            impactScarCoreLines = new LineRenderer[MaxScarPaths];
            for (var i = 0; i < MaxScarPaths; i++)
            {
                impactScarGlowLines[i] = CreateScarLine(
                    $"Burst Impact Tear Glow {i + 1}",
                    impactScarGlowMaterial,
                    definition.impactSortingOrder + 2);
                impactScarCoreLines[i] = CreateScarLine(
                    $"Burst Impact Tear Core {i + 1}",
                    impactScarCoreMaterial,
                    definition.impactSortingOrder + 3);
            }
        }

        private LineRenderer CreateScarLine(string name, Material material, int sortingOrder)
        {
            var target = new GameObject(name);
            target.transform.SetParent(transform, false);
            var line = target.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = false;
            line.positionCount = 0;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 3;
            line.numCornerVertices = 2;
            line.textureMode = LineTextureMode.Stretch;
            line.sharedMaterial = material;
            line.sortingOrder = sortingOrder;
            line.enabled = false;
            return line;
        }

        private GameObject CreateQuad(string name, Material material, int sortingOrder)
        {
            var target = VfxRuntimeUtility.CreatePrimitiveWithoutCollider(PrimitiveType.Quad, name, transform);
            var renderer = target.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;
            target.SetActive(false);
            return target;
        }

        private static void DisableQuadSurface(GameObject target)
        {
            var renderer = target != null ? target.GetComponent<MeshRenderer>() : null;
            if (renderer != null) renderer.enabled = false;
        }

        private static void ConfigureTrail(TrailRenderer trail, Material material, int sortingOrder)
        {
            trail.sharedMaterial = material;
            trail.alignment = LineAlignment.View;
            trail.time = 0.3f;
            trail.minVertexDistance = 0.025f;
            trail.numCapVertices = 6;
            trail.numCornerVertices = 4;
            trail.textureMode = LineTextureMode.Stretch;
            trail.sortingOrder = sortingOrder;
        }

        private void FaceCamera(Transform target)
        {
            if (Request.playerCamera != null)
                target.rotation = Request.playerCamera.transform.rotation;
        }

        private void AlignBolt(Transform target, Vector3 worldDirection)
        {
            if (Request.playerCamera == null)
            {
                var angle = Mathf.Atan2(worldDirection.y, worldDirection.x) * Mathf.Rad2Deg;
                target.rotation = Quaternion.Euler(0f, 0f, angle);
                return;
            }

            var cameraTransform = Request.playerCamera.transform;
            var horizontal = Vector3.Dot(worldDirection, cameraTransform.right);
            var vertical = Vector3.Dot(worldDirection, cameraTransform.up);
            var screenAngle = Mathf.Atan2(vertical, horizontal) * Mathf.Rad2Deg;
            target.rotation = cameraTransform.rotation * Quaternion.AngleAxis(screenAngle, Vector3.forward);
        }

        private static Color ResolveTierColor(BurstDamageTier tier)
        {
            switch (tier)
            {
                case BurstDamageTier.Magenta:
                    return new Color(0.94f, 0.025f, 0.34f, 1f);
                case BurstDamageTier.BrightYellow:
                    return new Color(1f, 0.68f, 0.025f, 1f);
                case BurstDamageTier.White:
                    return Color.white;
                default:
                    return new Color(0.3f, 0.025f, 0.62f, 1f);
            }
        }

        private static Color ResolveImpactRingColor(
            BurstDamageTier tier,
            Color resolvedTierColor,
            bool overrideColor)
        {
            if (overrideColor || tier != BurstDamageTier.DarkPurple)
                return resolvedTierColor;

            // The beam remains dark purple, while its impact ring uses a vivid
            // purple so the additive ring remains readable over a dark boss.
            return new Color(0.62f, 0.12f, 1f, 1f);
        }

        private void ResetVisuals()
        {
            chargeGlow.SetActive(false);
            projectileAura.SetActive(false);
            projectileGlow.SetActive(false);
            projectileCore.SetActive(false);
            impactRing.enabled = false;
            if (impactScarGlowLines != null && impactScarCoreLines != null)
            {
                for (var i = 0; i < Mathf.Min(impactScarGlowLines.Length, impactScarCoreLines.Length); i++)
                {
                    if (impactScarGlowLines[i] != null) impactScarGlowLines[i].enabled = false;
                    if (impactScarCoreLines[i] != null) impactScarCoreLines[i].enabled = false;
                }
            }
            impactScarPaths = null;
            activeScarPathCount = 0;
            glowTrail.emitting = false;
            coreTrail.emitting = false;
            glowTrail.Clear();
            coreTrail.Clear();
            chargeMotes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            travelSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        protected override void OnReturnedToPool()
        {
            ResetVisuals();
        }
    }
}
