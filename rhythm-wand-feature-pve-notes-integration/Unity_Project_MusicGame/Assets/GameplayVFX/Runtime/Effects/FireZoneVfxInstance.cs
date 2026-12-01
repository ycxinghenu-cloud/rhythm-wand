using UnityEngine;

namespace RhythmWand.GameplayVFX
{
    /// <summary>
    /// Layered procedural fire cast. The effect intentionally has no video,
    /// Boss animation, damage, or gameplay-rule dependency.
    /// </summary>
    public sealed class FireZoneVfxInstance : SpellVfxInstance
    {
        private const int RingSegments = 64;

        private GameObject chargeCore;
        private GameObject projectile;
        private GameObject impactFlash;
        private TrailRenderer projectileTrail;
        private TrailRenderer projectileCoreTrail;
        private LineRenderer chargeRingA;
        private LineRenderer chargeRingB;
        private LineRenderer shockwaveA;
        private LineRenderer shockwaveB;

        private ParticleSystem chargeMotes;
        private ParticleSystem projectileFlames;
        private ParticleSystem projectileSparks;
        private ParticleSystem outerFlames;
        private ParticleSystem innerFlames;
        private ParticleSystem embers;
        private ParticleSystem smoke;
        private ParticleSystem impactBurst;

        private Material coreMaterial;
        private Material trailMaterial;
        private Material whiteTrailMaterial;
        private Material flameMaterial;
        private Material innerFlameMaterial;
        private Material emberMaterial;
        private Material smokeMaterial;
        private Material impactMaterial;

        private bool projectileLaunched;
        private bool zoneStarted;
        private Vector3 impactPosition;

        protected override void OnPlay()
        {
            EnsureCreated();
            projectileLaunched = false;
            zoneStarted = false;
            impactPosition = TargetPosition;
            ResetVisuals();
            ApplyPalette();
            ConfigureChargeMotes();

            chargeCore.SetActive(true);
            chargeRingA.enabled = true;
            chargeRingB.enabled = true;
            chargeMotes.Play();
        }

        protected override void OnTick(float deltaTime)
        {
            // Keep pooled/hot-reloaded instances self-contained. Unity may keep
            // the effect component while one of its runtime-created children is
            // lost; callers should never need to know or rebuild those details.
            EnsureCreated();
            var definition = (FireZoneVfxDefinition)Definition;
            var chargeDuration = definition.chargeDuration * DurationScale;
            var travelDuration = definition.travelDuration * DurationScale;
            var zoneDuration = definition.zoneDuration * DurationScale;
            var fadeDuration = definition.fadeDuration * DurationScale;

            if (StopRequested)
            {
                StopParticles(false);
                HideCastingObjects();
                FadeImpactVisuals(1f - Mathf.Clamp01(StopElapsed / Mathf.Max(0.1f, fadeDuration)));
                if (StopElapsed >= Mathf.Max(0.1f, fadeDuration)) Complete();
                return;
            }

            if (Elapsed < chargeDuration)
            {
                UpdateCharge(definition, Elapsed / Mathf.Max(0.01f, chargeDuration));
                return;
            }

            if (!projectileLaunched) LaunchProjectile(definition);

            if (!zoneStarted)
            {
                var travelProgress = Mathf.Clamp01(
                    (Elapsed - chargeDuration) / Mathf.Max(0.01f, travelDuration));
                UpdateProjectile(definition, travelProgress);
                if (travelProgress >= 1f) StartZone(definition);
                return;
            }

            var zoneTime = Elapsed - chargeDuration - travelDuration;
            UpdateZoneOrigin();
            UpdateImpact(definition, zoneTime);

            if (zoneTime >= zoneDuration)
            {
                StopParticles(false);
                var fade = 1f - Mathf.Clamp01(
                    (zoneTime - zoneDuration) / Mathf.Max(0.1f, fadeDuration));
                FadeImpactVisuals(fade);
                if (zoneTime >= zoneDuration + fadeDuration) Complete();
            }
        }

        private void UpdateCharge(FireZoneVfxDefinition definition, float progress)
        {
            var center = SourcePosition;
            var eased = progress * progress * (3f - 2f * progress);
            FaceCamera(chargeCore.transform);
            chargeCore.transform.position = center;
            var pulse = 1f + Mathf.Sin(Elapsed * 34f) * 0.12f;
            var scale = Mathf.Lerp(0.045f, definition.projectileSize * 0.88f, eased)
                        * SizeScale * pulse;
            chargeCore.transform.localScale = Vector3.one * scale;
            chargeMotes.transform.position = center;

            var alpha = Mathf.Clamp01(progress * 1.8f);
            var radiusA = Mathf.Lerp(0.62f, 0.2f, eased) * SizeScale;
            var radiusB = Mathf.Lerp(0.22f, 0.52f, eased) * SizeScale;
            UpdateRing(
                chargeRingA,
                center,
                radiusA,
                Elapsed * 210f,
                0.018f * SizeScale,
                new Color(1f, 0.28f, 0.025f, alpha * 0.72f));
            UpdateRing(
                chargeRingB,
                center,
                radiusB,
                -Elapsed * 155f,
                0.011f * SizeScale,
                new Color(1f, 0.82f, 0.18f, alpha * 0.92f));
        }

        private void LaunchProjectile(FireZoneVfxDefinition definition)
        {
            projectileLaunched = true;
            chargeCore.SetActive(false);
            chargeRingA.enabled = false;
            chargeRingB.enabled = false;
            chargeMotes.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            projectile.transform.position = SourcePosition;
            if (projectileFlames != null) projectileFlames.transform.position = SourcePosition;
            if (projectileSparks != null) projectileSparks.transform.position = SourcePosition;
            projectile.SetActive(true);
            projectileTrail.Clear();
            projectileCoreTrail.Clear();
            projectileTrail.time = 0.6f * DurationScale;
            projectileTrail.startWidth = definition.trailWidth * SizeScale;
            projectileTrail.endWidth = 0f;
            projectileCoreTrail.time = 0.2f * DurationScale;
            projectileCoreTrail.startWidth = definition.trailCoreWidth * SizeScale;
            projectileCoreTrail.endWidth = 0f;
            projectileTrail.emitting = true;
            projectileCoreTrail.emitting = true;
            if (projectileFlames != null)
            {
                ConfigureProjectileFlames(definition);
                projectileFlames.Play();
            }
            if (projectileSparks != null)
            {
                ConfigureProjectileSparks();
                projectileSparks.Play();
            }
        }

        private void UpdateProjectile(FireZoneVfxDefinition definition, float progress)
        {
            impactPosition = TargetPosition;
            var start = SourcePosition;
            var cameraUp = Request.playerCamera != null
                ? Request.playerCamera.transform.up
                : Vector3.up;
            var cameraRight = Request.playerCamera != null
                ? Request.playerCamera.transform.right
                : Vector3.right;
            var lift = cameraUp * definition.arcHeight * SizeScale;
            var controlA = Vector3.Lerp(start, impactPosition, 0.28f) + lift;
            var controlB = Vector3.Lerp(start, impactPosition, 0.72f) + lift * 0.48f;
            var position = CubicBezier(start, controlA, controlB, impactPosition, progress);
            var sway = Mathf.Sin(progress * Mathf.PI * 3f + Elapsed * 17f)
                       * 0.035f * SizeScale * Mathf.Sin(progress * Mathf.PI);
            position += cameraRight * sway;

            projectile.transform.position = position;
            FaceCamera(projectile.transform);
            var pulse = 1f + Mathf.Sin(Elapsed * 38f) * 0.14f;
            var arrivalBoost = Mathf.Lerp(0.92f, 1.12f, progress * progress);
            projectile.transform.localScale = Vector3.one
                                              * definition.projectileSize
                                              * 0.48f
                                              * SizeScale
                                              * pulse
                                              * arrivalBoost;
            if (projectileFlames != null) projectileFlames.transform.position = position;
            if (projectileSparks != null) projectileSparks.transform.position = position;
        }

        private void StartZone(FireZoneVfxDefinition definition)
        {
            zoneStarted = true;
            impactPosition = TargetPosition;
            projectileTrail.emitting = false;
            projectileCoreTrail.emitting = false;
            projectile.SetActive(false);
            projectileFlames?.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            projectileSparks?.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            impactFlash.SetActive(true);
            impactFlash.transform.position = impactPosition;
            FaceCamera(impactFlash.transform);
            shockwaveA.enabled = true;
            shockwaveB.enabled = true;

            ConfigureFlames(outerFlames, false, definition);
            ConfigureFlames(innerFlames, true, definition);
            ConfigureEmbers(definition);
            ConfigureSmoke(definition);
            ConfigureImpactBurst(definition);
            UpdateZoneOrigin();

            outerFlames.Play();
            innerFlames.Play();
            embers.Play();
            smoke.Play();
            impactBurst.Play();

            // Boss reactions remain owned by the gameplay/Boss module.
            SignalImpact(impactPosition);
        }

        private void UpdateImpact(FireZoneVfxDefinition definition, float zoneTime)
        {
            impactFlash.transform.position = impactPosition;
            FaceCamera(impactFlash.transform);
            var flashProgress = Mathf.Clamp01(zoneTime / 0.2f);
            var flashAlpha = 1f - flashProgress;
            impactFlash.transform.localScale = Vector3.one
                                               * definition.impactSize
                                               * SizeScale
                                               * Mathf.Lerp(0.28f, 1.65f, flashProgress);
            SetMaterialColor(
                impactMaterial,
                new Color(1f, 0.82f, 0.28f, flashAlpha * flashAlpha));
            if (flashProgress >= 1f) impactFlash.SetActive(false);

            UpdateShockwave(
                shockwaveA,
                definition,
                zoneTime / 0.38f,
                new Color(1f, 0.32f, 0.04f, 0.78f));
            UpdateShockwave(
                shockwaveB,
                definition,
                (zoneTime - 0.085f) / 0.52f,
                new Color(1f, 0.82f, 0.18f, 0.56f));
        }

        private void UpdateShockwave(
            LineRenderer line,
            FireZoneVfxDefinition definition,
            float rawProgress,
            Color baseColor)
        {
            if (rawProgress < 0f)
            {
                line.enabled = false;
                return;
            }

            var progress = Mathf.Clamp01(rawProgress);
            line.enabled = progress < 1f;
            if (!line.enabled) return;
            var radius = Mathf.Lerp(0.08f, definition.shockwaveSize, 1f - Mathf.Pow(1f - progress, 3f));
            var color = baseColor;
            color.a *= 1f - progress;
            UpdateRing(
                line,
                impactPosition,
                radius * SizeScale,
                0f,
                Mathf.Lerp(0.085f, 0.012f, progress) * SizeScale,
                color);
        }

        private void FadeImpactVisuals(float alpha)
        {
            if (impactFlash != null && impactFlash.activeSelf)
                SetMaterialColor(impactMaterial, new Color(1f, 0.6f, 0.12f, alpha * 0.6f));
            FadeLine(shockwaveA, alpha);
            FadeLine(shockwaveB, alpha);
        }

        private static void FadeLine(LineRenderer line, float alpha)
        {
            if (line == null) return;
            var color = line.startColor;
            color.a *= alpha;
            line.startColor = line.endColor = color;
        }

        private void UpdateZoneOrigin()
        {
            impactPosition = TargetPosition;
            var origin = impactPosition + Vector3.down * 0.82f * SizeScale;
            if (outerFlames != null) outerFlames.transform.position = origin;
            if (innerFlames != null)
                innerFlames.transform.position = origin + Vector3.down * 0.04f * SizeScale;
            if (embers != null) embers.transform.position = origin;
            if (smoke != null) smoke.transform.position = origin + Vector3.up * 0.25f * SizeScale;
        }

        private void ConfigureChargeMotes()
        {
            var main = chargeMotes.main;
            main.loop = true;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.065f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.32f, 0.035f, 0.8f),
                new Color(1f, 0.9f, 0.32f, 1f));
            var emission = chargeMotes.emission;
            emission.enabled = true;
            emission.rateOverTime = 34f * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = chargeMotes.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.42f * SizeScale;
            shape.radiusThickness = 1f;
        }

        private void ConfigureProjectileFlames(FireZoneVfxDefinition definition)
        {
            projectileFlames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = projectileFlames.main;
            main.loop = true;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.32f);
            main.startSize = new ParticleSystem.MinMaxCurve(
                definition.projectileSize * 0.32f * SizeScale,
                definition.projectileSize * 0.74f * SizeScale);
            main.startColor = Color.white;
            main.gravityModifier = 0f;

            var emission = projectileFlames.emission;
            emission.enabled = true;
            emission.rateOverTime = definition.projectileFlameRate * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());

            var shape = projectileFlames.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = definition.projectileSize * 0.27f * SizeScale;
            shape.radiusThickness = 1f;

            var colorOverLifetime = projectileFlames.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 1f, 0.78f), 0f),
                    new GradientColorKey(new Color(1f, 0.64f, 0.08f), 0.42f),
                    new GradientColorKey(new Color(1f, 0.12f, 0.008f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.35f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.72f, 0.62f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = gradient;

            var sizeOverLifetime = projectileFlames.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.35f),
                    new Keyframe(0.16f, 1f),
                    new Keyframe(0.72f, 0.66f),
                    new Keyframe(1f, 0.05f)));

            var noise = projectileFlames.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.High;
            noise.strength = 0.1f * SizeScale;
            noise.frequency = 1.45f;
            noise.scrollSpeed = 0.8f;
            noise.damping = true;

            var renderer = projectileFlames.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortingOrder = 114;
        }

        private void ConfigureProjectileSparks()
        {
            var definition = (FireZoneVfxDefinition)Definition;
            projectileSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = projectileSparks.main;
            main.loop = true;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.58f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.048f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.18f, 0.008f, 0.88f),
                new Color(1f, 1f, 0.72f, 1f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(0.32f, 0.68f);
            var emission = projectileSparks.emission;
            emission.enabled = true;
            emission.rateOverTime = definition.projectileSparkRate * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = projectileSparks.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = definition.projectileSize * 0.3f * SizeScale;
            shape.radiusThickness = 1f;

            var velocity = projectileSparks.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Unity requires X/Y/Z to use the same MinMaxCurve mode. Keep the
            // lateral axes at zero while retaining randomized downward fall.
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(
                -0.52f * SizeScale,
                -0.18f * SizeScale);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var colorOverLifetime = projectileSparks.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = FadeOutGradient(
                new Color(1f, 1f, 0.72f),
                new Color(1f, 0.08f, 0.002f));

            var sizeOverLifetime = projectileSparks.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 1f),
                    new Keyframe(0.58f, 0.72f),
                    new Keyframe(1f, 0.05f)));

            var renderer = projectileSparks.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.08f;
            renderer.lengthScale = 1.35f;
            renderer.sortingOrder = 115;
        }

        private void ConfigureFlames(
            ParticleSystem system,
            bool inner,
            FireZoneVfxDefinition definition)
        {
            system.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            var main = system.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = inner
                ? new ParticleSystem.MinMaxCurve(0.3f, 0.68f)
                : new ParticleSystem.MinMaxCurve(0.48f, 1.05f);
            main.startSpeed = inner
                ? new ParticleSystem.MinMaxCurve(1.25f, 2.45f)
                : new ParticleSystem.MinMaxCurve(0.72f, 1.72f);
            main.startSize = inner
                ? new ParticleSystem.MinMaxCurve(0.16f * SizeScale, 0.48f * SizeScale)
                : new ParticleSystem.MinMaxCurve(0.28f * SizeScale, 0.9f * SizeScale);
            main.startColor = Color.white;

            var emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = (inner ? definition.innerFlameRate : definition.flameRate)
                                    * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());

            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = inner ? 7f : 14f;
            shape.radius = definition.radius * SizeScale * (inner ? 0.34f : 0.56f);
            shape.radiusThickness = 1f;

            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                inner
                    ? new[]
                    {
                        new GradientColorKey(new Color(1f, 1f, 0.72f), 0f),
                        new GradientColorKey(new Color(1f, 0.64f, 0.08f), 0.48f),
                        new GradientColorKey(new Color(1f, 0.12f, 0.01f), 1f)
                    }
                    : new[]
                    {
                        new GradientColorKey(new Color(1f, 0.62f, 0.07f), 0f),
                        new GradientColorKey(new Color(1f, 0.17f, 0.015f), 0.58f),
                        new GradientColorKey(new Color(0.2f, 0.012f, 0.005f), 1f)
                    },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.08f),
                    new GradientAlphaKey(0.82f, 0.58f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = gradient;

            var sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.12f),
                    new Keyframe(0.16f, 1f),
                    new Keyframe(0.72f, 0.68f),
                    new Keyframe(1f, 0.05f)));

            var noise = system.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.High;
            noise.strength = inner ? 0.13f : 0.24f;
            noise.frequency = inner ? 1.05f : 0.72f;
            noise.scrollSpeed = 0.48f;
            noise.damping = true;

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = inner ? 0.11f : 0.16f;
            renderer.lengthScale = inner ? 2.1f : 1.65f;
        }

        private void ConfigureEmbers(FireZoneVfxDefinition definition)
        {
            embers.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            var main = embers.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.22f, 0.01f, 0.9f),
                new Color(1f, 0.94f, 0.42f, 1f));
            main.gravityModifier = new ParticleSystem.MinMaxCurve(0.08f);
            var emission = embers.emission;
            emission.enabled = true;
            emission.rateOverTime = definition.sparkRate * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = embers.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 24f;
            shape.radius = definition.radius * 0.48f * SizeScale;
            var colorOverLifetime = embers.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = FadeOutGradient(
                new Color(1f, 0.92f, 0.36f),
                new Color(1f, 0.08f, 0.005f));
        }

        private void ConfigureSmoke(FireZoneVfxDefinition definition)
        {
            smoke.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            var main = smoke.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.25f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.22f, 0.62f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f * SizeScale, 0.95f * SizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.09f, 0.06f, 0.075f, 0.16f),
                new Color(0.2f, 0.12f, 0.1f, 0.22f));
            var emission = smoke.emission;
            emission.enabled = true;
            emission.rateOverTime = definition.smokeRate * RuntimeIntensity;
            emission.SetBursts(System.Array.Empty<ParticleSystem.Burst>());
            var shape = smoke.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = definition.radius * 0.42f * SizeScale;
            var sizeOverLifetime = smoke.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(1f, 1.75f)));
            var colorOverLifetime = smoke.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.18f, 0.11f, 0.1f), 0f),
                    new GradientColorKey(new Color(0.055f, 0.05f, 0.065f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.22f, 0.2f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = gradient;
            var noise = smoke.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.High;
            noise.strength = 0.34f;
            noise.frequency = 0.42f;
            noise.scrollSpeed = 0.16f;
            noise.damping = true;
        }

        private void ConfigureImpactBurst(FireZoneVfxDefinition definition)
        {
            impactBurst.transform.position = impactPosition;
            impactBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            VfxRuntimeUtility.ConfigureBurst(
                impactBurst,
                new Color(1f, 0.52f, 0.08f, 1f),
                Mathf.RoundToInt(62f * RuntimeIntensity),
                0.58f,
                3.25f * RuntimeIntensity,
                definition.impactSize * 0.22f * SizeScale);
        }

        private void ApplyPalette()
        {
            SetMaterialColor(coreMaterial, new Color(1f, 0.96f, 0.72f, 1f));
            SetMaterialColor(whiteTrailMaterial, Color.white);
            SetMaterialColor(trailMaterial, new Color(1f, 0.2f, 0.012f, 0.82f));
            SetMaterialColor(flameMaterial, Color.white);
            SetMaterialColor(innerFlameMaterial, Color.white);
            SetMaterialColor(emberMaterial, Color.white);
            SetMaterialColor(smokeMaterial, Color.white);
            SetMaterialColor(impactMaterial, new Color(1f, 0.78f, 0.2f, 1f));
        }

        private void EnsureCreated()
        {
            if (projectile != null)
            {
                EnsureRefinedProjectileLayers();
                return;
            }

            coreMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 2.7f);
            trailMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 2.15f);
            whiteTrailMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 3.7f);
            flameMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, true, 1.75f);
            innerFlameMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, true, 2.45f);
            emberMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 2.3f);
            smokeMaterial = VfxRuntimeUtility.CreateSmokeMaterial(Color.white);
            impactMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 3.1f);

            chargeCore = CreateQuad("Fire Charge Core", coreMaterial);
            projectile = CreateQuad("Fire Projectile Core", coreMaterial);
            impactFlash = CreateQuad("Fire Impact Flash", impactMaterial);
            chargeRingA = CreateRing("Charge Ring A", trailMaterial);
            chargeRingB = CreateRing("Charge Ring B", trailMaterial);
            shockwaveA = CreateRing("Impact Shockwave A", trailMaterial);
            shockwaveB = CreateRing("Impact Shockwave B", trailMaterial);

            projectileTrail = projectile.AddComponent<TrailRenderer>();
            projectileTrail.sharedMaterial = trailMaterial;
            projectileTrail.alignment = LineAlignment.View;
            projectileTrail.numCapVertices = 6;
            projectileTrail.numCornerVertices = 4;
            projectileTrail.textureMode = LineTextureMode.Stretch;
            projectileTrail.startColor = new Color(1f, 0.34f, 0.02f, 0.92f);
            projectileTrail.endColor = new Color(0.78f, 0.025f, 0.001f, 0f);
            projectileTrail.minVertexDistance = 0.025f;
            projectileTrail.sortingOrder = 111;

            projectileCoreTrail = CreateProjectileCoreTrail();

            projectile.GetComponent<MeshRenderer>().sortingOrder = 113;

            chargeMotes = VfxRuntimeUtility.CreateParticleSystem(transform, "Fire Charge Motes", emberMaterial, 128);
            projectileFlames = VfxRuntimeUtility.CreateParticleSystem(transform, "Layered Projectile Flames", innerFlameMaterial, 192);
            projectileSparks = VfxRuntimeUtility.CreateParticleSystem(transform, "Projectile Sparks", emberMaterial, 192);
            outerFlames = VfxRuntimeUtility.CreateParticleSystem(transform, "Outer Procedural Flames", flameMaterial, 384);
            innerFlames = VfxRuntimeUtility.CreateParticleSystem(transform, "Inner Procedural Flames", innerFlameMaterial, 256);
            embers = VfxRuntimeUtility.CreateParticleSystem(transform, "Fire Embers", emberMaterial, 256);
            smoke = VfxRuntimeUtility.CreateParticleSystem(transform, "Fire Smoke", smokeMaterial, 160);
            impactBurst = VfxRuntimeUtility.CreateParticleSystem(transform, "Fire Impact Burst", emberMaterial, 192);
        }

        private void EnsureRefinedProjectileLayers()
        {
            // Unity can preserve an older pooled instance during a script hot
            // reload. Repair newly-added visual layers behind the existing
            // public spell interface instead of requiring callers to rebuild it.
            if (whiteTrailMaterial == null)
                whiteTrailMaterial = VfxRuntimeUtility.CreateAdditiveLineMaterial(Color.white, 3.7f);
            if (flameMaterial == null)
                flameMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, true, 1.75f);
            if (innerFlameMaterial == null)
                innerFlameMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, true, 2.45f);
            if (emberMaterial == null)
                emberMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 2.3f);
            if (smokeMaterial == null)
                smokeMaterial = VfxRuntimeUtility.CreateSmokeMaterial(Color.white);
            if (impactMaterial == null)
                impactMaterial = VfxRuntimeUtility.CreateAdditiveParticleMaterial(Color.white, false, 3.1f);

            if (projectileCoreTrail == null)
                projectileCoreTrail = CreateProjectileCoreTrail();
            if (projectileFlames == null)
                projectileFlames = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Layered Projectile Flames",
                    innerFlameMaterial,
                    192);
            if (projectileSparks == null)
                projectileSparks = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Projectile Sparks",
                    emberMaterial,
                    192);
            if (outerFlames == null)
                outerFlames = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Outer Procedural Flames",
                    flameMaterial,
                    384);
            if (innerFlames == null)
                innerFlames = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Inner Procedural Flames",
                    innerFlameMaterial,
                    256);
            if (embers == null)
                embers = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Fire Embers",
                    emberMaterial,
                    256);
            if (smoke == null)
                smoke = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Fire Smoke",
                    smokeMaterial,
                    160);
            if (impactBurst == null)
                impactBurst = VfxRuntimeUtility.CreateParticleSystem(
                    transform,
                    "Fire Impact Burst",
                    emberMaterial,
                    192);

            SetMaterialColor(whiteTrailMaterial, Color.white);
        }

        private TrailRenderer CreateProjectileCoreTrail()
        {
            // TrailRenderer cannot be added twice to the projectile object in
            // current Unity versions. Keep the white core trail on a dedicated
            // child so it can coexist with the orange outer trail. Reuse that
            // child when a pooled instance is repaired after a hot reload.
            const string coreTrailName = "Fire Projectile White Core Trail";
            var child = projectile.transform.Find(coreTrailName);
            if (child == null)
            {
                var childObject = new GameObject(coreTrailName);
                child = childObject.transform;
                child.SetParent(projectile.transform, false);
            }

            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;

            var trail = child.GetComponent<TrailRenderer>();
            if (trail == null) trail = child.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = whiteTrailMaterial;
            trail.alignment = LineAlignment.View;
            trail.numCapVertices = 6;
            trail.numCornerVertices = 4;
            trail.textureMode = LineTextureMode.Stretch;
            trail.startColor = Color.white;
            trail.endColor = new Color(1f, 0.48f, 0.05f, 0f);
            trail.minVertexDistance = 0.025f;
            trail.sortingOrder = 112;
            return trail;
        }

        private GameObject CreateQuad(string name, Material material)
        {
            var target = VfxRuntimeUtility.CreatePrimitiveWithoutCollider(PrimitiveType.Quad, name, transform);
            target.GetComponent<Renderer>().sharedMaterial = material;
            target.SetActive(false);
            return target;
        }

        private LineRenderer CreateRing(string name, Material material)
        {
            var target = new GameObject(name);
            target.transform.SetParent(transform, false);
            var line = target.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = RingSegments;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 4;
            line.numCornerVertices = 3;
            line.textureMode = LineTextureMode.Tile;
            line.sharedMaterial = material;
            line.enabled = false;
            return line;
        }

        private void UpdateRing(
            LineRenderer line,
            Vector3 center,
            float radius,
            float rotationDegrees,
            float width,
            Color color)
        {
            var right = Request.playerCamera != null
                ? Request.playerCamera.transform.right
                : Vector3.right;
            var up = Request.playerCamera != null
                ? Request.playerCamera.transform.up
                : Vector3.up;
            var rotation = rotationDegrees * Mathf.Deg2Rad;
            for (var i = 0; i < RingSegments; i++)
            {
                var angle = i / (float)RingSegments * Mathf.PI * 2f + rotation;
                line.SetPosition(i, center + right * Mathf.Cos(angle) * radius + up * Mathf.Sin(angle) * radius);
            }
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
        }

        private void FaceCamera(Transform target)
        {
            if (Request.playerCamera != null)
                target.rotation = Request.playerCamera.transform.rotation;
        }

        private static Vector3 CubicBezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            var inverse = 1f - t;
            return inverse * inverse * inverse * a
                   + 3f * inverse * inverse * t * b
                   + 3f * inverse * t * t * c
                   + t * t * t * d;
        }

        private static Gradient FadeOutGradient(Color start, Color end)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(0.75f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            return gradient;
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            VfxRuntimeUtility.SetColor(material, color);
        }

        private void HideCastingObjects()
        {
            if (chargeCore != null) chargeCore.SetActive(false);
            if (projectile != null) projectile.SetActive(false);
            if (projectileTrail != null) projectileTrail.emitting = false;
            if (projectileCoreTrail != null) projectileCoreTrail.emitting = false;
            if (chargeRingA != null) chargeRingA.enabled = false;
            if (chargeRingB != null) chargeRingB.enabled = false;
        }

        private void StopParticles(bool clear)
        {
            var behavior = clear
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting;
            chargeMotes?.Stop(true, behavior);
            projectileFlames?.Stop(true, behavior);
            projectileSparks?.Stop(true, behavior);
            outerFlames?.Stop(true, behavior);
            innerFlames?.Stop(true, behavior);
            embers?.Stop(true, behavior);
            smoke?.Stop(true, behavior);
            impactBurst?.Stop(true, behavior);
        }

        private void ResetVisuals()
        {
            HideCastingObjects();
            impactFlash.SetActive(false);
            shockwaveA.enabled = false;
            shockwaveB.enabled = false;
            projectileTrail.Clear();
            projectileCoreTrail.Clear();
            StopParticles(true);
        }

        protected override void OnReturnedToPool()
        {
            if (projectileTrail != null)
            {
                projectileTrail.emitting = false;
                projectileTrail.Clear();
            }
            if (projectileCoreTrail != null)
            {
                projectileCoreTrail.emitting = false;
                projectileCoreTrail.Clear();
            }
            ResetVisuals();
        }
    }
}
