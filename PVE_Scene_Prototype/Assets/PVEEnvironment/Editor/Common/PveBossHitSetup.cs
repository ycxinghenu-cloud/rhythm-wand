#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    public static class PveBossHitSetup
    {
        public static void Configure(GameObject boss, Button normal, Button fire)
        {
            var renderer = boss.GetComponent<SpriteRenderer>();
            renderer.sharedMaterial = Material("BossHit", "PVE/Boss Hit");
            var feedback = boss.GetComponent<PveBossHitFeedback>() ?? boss.AddComponent<PveBossHitFeedback>();
            var old = boss.transform.Find("BossHitFlames");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var flameObject = new GameObject("BossHitFlames");
            flameObject.transform.SetParent(boss.transform, false);
            var particles = flameObject.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var height = renderer.sprite.bounds.size.y;
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 2;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(height * 0.25f, height * 0.55f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(height * 0.045f, height * 0.10f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(height * 0.15f, height * 0.30f);
            main.startSizeZ = 1;
            main.startColor = new Color(1, 1, 1, 0.65f);
            main.maxParticles = 180;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = particles.emission;
            emission.rateOverTime = 65;
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.rotation = new Vector3(-90, 0, 0);
            shape.scale = new Vector3(renderer.sprite.bounds.size.x * 0.65f, height * 0.18f, 0.01f);
            var colors = particles.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1, 0.45f, 0.15f), 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.8f, 0.12f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0, 1) });
            colors.color = gradient;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0.2f));
            var particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = Material("BossFlame", "PVE/Boss Flame");
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.sortingLayerID = renderer.sortingLayerID;
            particleRenderer.sortingOrder = renderer.sortingOrder + 2;
            feedback.Configure(particles, normal.GetComponentInChildren<Text>(), fire.GetComponentInChildren<Text>());
            UnityEventTools.AddPersistentListener(normal.onClick, feedback.PlayNormalAttack);
            UnityEventTools.AddPersistentListener(fire.onClick, feedback.PlayFireAttack);
            EditorUtility.SetDirty(feedback);
        }

        private static Material Material(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException($"Missing or invalid shader: {shaderName}");
            var path = $"Assets/PVEEnvironment/BossPreview/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else material.shader = shader;
            return material;
        }

        [MenuItem("PVE Environment/Common/Install or Refresh Boss Hit Effects")]
        public static void Install()
        {
            PveBossFormSetup.InstallAndValidate();
            Debug.Log("BOSS_HIT_EFFECTS_INSTALLED");
        }
    }
}
#endif
