#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using PveEnvironment.CombatVFX;
using RhythmWand.GameplayVFX;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment.Editor
{
    internal static class PveCombatVfxSceneInstaller
    {
        private const string RuneDefinitionPath =
            "Assets/GameplayVFX/Configs/VFXDef_RuneBeam.asset";
        private const string FireDefinitionPath =
            "Assets/GameplayVFX/Configs/VFXDef_FireZone.asset";
        private const string ShieldDefinitionPath =
            "Assets/GameplayVFX/Configs/VFXDef_Protego.asset";
        private const string HealDefinitionPath =
            "Assets/GameplayVFX/Configs/VFXDef_Heal.asset";

        private static readonly string[] ScenePaths =
        {
            "Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_ForbiddenForest_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_Chamber_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_BattleBridge_Prototype.unity",
            "Assets/PVEEnvironment/Scenes/PVE_MinistryAtrium_Prototype.unity"
        };

        [MenuItem("PVE Environment/Combat VFX/Install or Refresh In All Scenes")]
        public static void InstallOrRefreshAllScenes()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigureFireDefinition();
            var p1Layer = EnsureLayer("PVE_Player1VFX");
            var p2Layer = EnsureLayer("PVE_Player2VFX");
            if (p1Layer < 0 || p2Layer < 0)
            {
                Debug.LogError("PVE Combat VFX: two free Unity layers are required.");
                return;
            }

            foreach (var scenePath in ScenePaths)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                {
                    Debug.LogWarning($"PVE Combat VFX skipped missing scene: {scenePath}");
                    continue;
                }
                InstallIntoScene(scenePath, p1Layer, p2Layer);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("PVE Combat VFX installed without replacing existing scene or Boss logic.");
        }

        [MenuItem("PVE Environment/Combat VFX/Validate Current Scene")]
        public static void ValidateCurrentScene()
        {
            var required = new[]
            {
                "PVE_Environment/CombatVFX",
                "PVE_Environment/CombatVFX/BossSpellTarget",
                "PVE_Environment/CombatVFX/Player1VFX/SelfAnchor",
                "PVE_Environment/CombatVFX/Player1VFX/CastOrigin",
                "PVE_Environment/CombatVFX/Player2VFX/SelfAnchor",
                "PVE_Environment/CombatVFX/Player2VFX/CastOrigin"
            };
            var missing = required.Where(path => GameObject.Find(path) == null).ToArray();
            if (missing.Length == 0)
                Debug.Log("PVE Combat VFX validation passed.");
            else
                Debug.LogError("PVE Combat VFX missing:\n" + string.Join("\n", missing));
        }

        private static void InstallIntoScene(string scenePath, int p1Layer, int p2Layer)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var environment = GameObject.Find("PVE_Environment");
            var bossAnchor = GameObject.Find("PVE_Environment/GameplayAnchors/BossAnchor")?.transform;
            var p1Camera = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P1Camera")?.GetComponent<Camera>();
            var p2Camera = GameObject.Find("PVE_Environment/PreviewOnly/Preview_P2Camera")?.GetComponent<Camera>();
            if (environment == null || bossAnchor == null || p1Camera == null || p2Camera == null)
            {
                Debug.LogError($"PVE Combat VFX: required anchors/cameras missing in {scenePath}.");
                return;
            }

            var combatRoot = EnsureChild(environment.transform, "CombatVFX");
            var director = combatRoot.GetComponent<SpellVfxDirector>()
                           ?? combatRoot.gameObject.AddComponent<SpellVfxDirector>();
            var bridge = combatRoot.GetComponent<PveCombatVfxBridge>()
                         ?? combatRoot.gameObject.AddComponent<PveCombatVfxBridge>();
            var demo = combatRoot.GetComponent<PveCombatVfxDemoPanel>()
                       ?? combatRoot.gameObject.AddComponent<PveCombatVfxDemoPanel>();

            var bossTarget = EnsureChild(combatRoot, "BossSpellTarget");
            var bossPreview = bossAnchor.Find("BossVideoPreview");
            bossTarget.position = bossPreview != null
                ? bossPreview.position + Vector3.up * 0.25f
                : bossAnchor.position + Vector3.up * 2.8f;

            var p1 = EnsurePlayerRig(combatRoot, "Player1VFX", 1, p1Layer, new Vector3(-3.15f, -3.75f, 0f));
            var p2 = EnsurePlayerRig(combatRoot, "Player2VFX", 2, p2Layer, new Vector3(3.15f, -3.75f, 0f));
            var p1Canvas = EnsureScreenCanvas(combatRoot, "Player1ScreenFXCanvas", p1Camera, p1Layer);
            var p2Canvas = EnsureScreenCanvas(combatRoot, "Player2ScreenFXCanvas", p2Camera, p2Layer);

            p1Camera.cullingMask = (p1Camera.cullingMask | (1 << p1Layer)) & ~(1 << p2Layer);
            p2Camera.cullingMask = (p2Camera.cullingMask | (1 << p2Layer)) & ~(1 << p1Layer);

            AssignDefinitions(director);
            AssignBridge(bridge, director, bossTarget, p1, p1Camera, p1Canvas, p1Layer, p2, p2Camera, p2Canvas, p2Layer);
            var demoSerialized = new SerializedObject(demo);
            demoSerialized.FindProperty("bridge").objectReferenceValue = bridge;
            demoSerialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static PlayerRig EnsurePlayerRig(
            Transform parent,
            string name,
            int playerId,
            int layer,
            Vector3 castPosition)
        {
            var root = EnsureChild(parent, name);
            SetLayerRecursively(root.gameObject, layer);
            var castOrigin = EnsureChild(root, "CastOrigin");
            var selfAnchor = EnsureChild(root, "SelfAnchor");
            castOrigin.position = castPosition;
            selfAnchor.position = new Vector3(0f, -4.15f, 0f);
            return new PlayerRig(playerId, castOrigin, selfAnchor);
        }

        private static Canvas EnsureScreenCanvas(Transform parent, string name, Camera camera, int layer)
        {
            var existing = parent.Find(name);
            GameObject target;
            if (existing == null)
            {
                target = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                target.transform.SetParent(parent, false);
            }
            else
                target = existing.gameObject;

            SetLayerRecursively(target, layer);
            var canvas = target.GetComponent<Canvas>() ?? target.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            canvas.sortingOrder = 500;
            var scaler = target.GetComponent<CanvasScaler>() ?? target.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960f, 1080f);
            if (target.GetComponent<GraphicRaycaster>() == null) target.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static void AssignBridge(
            PveCombatVfxBridge bridge,
            SpellVfxDirector director,
            Transform bossTarget,
            PlayerRig p1,
            Camera p1Camera,
            Canvas p1Canvas,
            int p1Layer,
            PlayerRig p2,
            Camera p2Camera,
            Canvas p2Canvas,
            int p2Layer)
        {
            var serialized = new SerializedObject(bridge);
            serialized.FindProperty("director").objectReferenceValue = director;
            serialized.FindProperty("bossTarget").objectReferenceValue = bossTarget;
            var players = serialized.FindProperty("players");
            players.arraySize = 2;
            AssignPlayer(players.GetArrayElementAtIndex(0), p1, p1Camera, p1Canvas, p1Layer);
            AssignPlayer(players.GetArrayElementAtIndex(1), p2, p2Camera, p2Canvas, p2Layer);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AssignPlayer(
            SerializedProperty property,
            PlayerRig rig,
            Camera camera,
            Canvas canvas,
            int layer)
        {
            property.FindPropertyRelative("playerId").intValue = rig.PlayerId;
            property.FindPropertyRelative("playerCamera").objectReferenceValue = camera;
            property.FindPropertyRelative("castOrigin").objectReferenceValue = rig.CastOrigin;
            property.FindPropertyRelative("selfAnchor").objectReferenceValue = rig.SelfAnchor;
            property.FindPropertyRelative("screenFxCanvas").objectReferenceValue = canvas;
            property.FindPropertyRelative("renderLayer").intValue = layer;
        }

        private static void AssignDefinitions(SpellVfxDirector director)
        {
            var definitions = new SpellVfxDefinition[]
            {
                AssetDatabase.LoadAssetAtPath<RuneBeamVfxDefinition>(RuneDefinitionPath),
                AssetDatabase.LoadAssetAtPath<FireZoneVfxDefinition>(FireDefinitionPath),
                AssetDatabase.LoadAssetAtPath<ProtegoVfxDefinition>(ShieldDefinitionPath),
                AssetDatabase.LoadAssetAtPath<HealVfxDefinition>(HealDefinitionPath)
            };
            var serialized = new SerializedObject(director);
            var list = serialized.FindProperty("definitions");
            list.arraySize = definitions.Length;
            for (var i = 0; i < definitions.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureFireDefinition()
        {
            var fireDefinition = AssetDatabase.LoadAssetAtPath<FireZoneVfxDefinition>(FireDefinitionPath);
            if (fireDefinition == null)
            {
                Debug.LogError("PVE Combat VFX: fire definition is missing.");
                return;
            }
            fireDefinition.chargeDuration = 0.18f;
            fireDefinition.travelDuration = 0.42f;
            fireDefinition.zoneDuration = 2.8f;
            fireDefinition.fadeDuration = 0.8f;
            fireDefinition.radius = 1.1f;
            fireDefinition.flameRate = 58f;
            fireDefinition.innerFlameRate = 28f;
            fireDefinition.sparkRate = 22f;
            fireDefinition.smokeRate = 5f;
            fireDefinition.projectileSize = 0.24f;
            fireDefinition.trailWidth = 0.22f;
            fireDefinition.arcHeight = 0.65f;
            fireDefinition.impactSize = 1.2f;
            fireDefinition.shockwaveSize = 2.1f;
            EditorUtility.SetDirty(fireDefinition);
        }

        private static int EnsureLayer(string layerName)
        {
            var existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (var i = 8; i < 32; i++)
            {
                var layer = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(layer.stringValue)) continue;
                layer.stringValue = layerName;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                return i;
            }
            return -1;
        }

        private static Transform EnsureChild(Transform parent, string name)
        {
            var existing = parent.Find(name);
            if (existing != null) return existing;
            var target = new GameObject(name);
            target.transform.SetParent(parent, false);
            return target.transform;
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
        }

        private readonly struct PlayerRig
        {
            public PlayerRig(int playerId, Transform castOrigin, Transform selfAnchor)
            {
                PlayerId = playerId;
                CastOrigin = castOrigin;
                SelfAnchor = selfAnchor;
            }

            public int PlayerId { get; }
            public Transform CastOrigin { get; }
            public Transform SelfAnchor { get; }
        }
    }

}
#endif
