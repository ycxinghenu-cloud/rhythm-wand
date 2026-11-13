#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace PveEnvironment.Editor
{
    public static class PveMinistryAtriumSceneSetup
    {
        public const string ScenePath =
            "Assets/PVEEnvironment/Scenes/PVE_MinistryAtrium_Prototype.unity";

        private static readonly PveIsolatedSceneConfig Config = new()
        {
            DisplayName = "Ministry Atrium",
            ScenePath = ScenePath,
            BackgroundPath = "Assets/PVEEnvironment/Background/SPR_PVE_MinistryAtrium_Base.png",
            DustMaterialPath = "Assets/PVEEnvironment/VFX/MinistryAtrium/Materials/MAT_MinistryAtrium_Motes.mat",
            MistMaterialPath = "Assets/PVEEnvironment/VFX/MinistryAtrium/Materials/MAT_MinistryAtrium_Haze.mat",
            VolumeProfilePath = "Assets/PVEEnvironment/Lighting/PVE_MinistryAtrium_VolumeProfile.asset",
            MistObjectName = "VFX_MinistryAtriumHaze",
            PreviewFileName = "PVE_MinistryAtriumPreview.png",
            DustMaterialColor = new Color(0.78f, 0.56f, 1f, 0.72f),
            DustColorMin = new Color(0.38f, 0.78f, 0.72f, 0.18f),
            DustColorMax = new Color(0.92f, 0.48f, 1f, 0.60f),
            MistMaterialColor = new Color(0.46f, 0.42f, 0.72f, 0.55f),
            MistColorMin = new Color(0.32f, 0.42f, 0.66f, 0.24f),
            MistColorMax = new Color(0.66f, 0.42f, 0.76f, 0.42f),
            DustEmission = 16f,
            MistEmission = 1.1f,
            MistVelocityX = 0.020f,
            MistVelocityY = 0.010f,
            BossLocalPosition = new Vector3(0f, 1.90f, 0f),
            BossLocalScale = new Vector3(0.70f, 0.70f, 1f)
        };

        [MenuItem("PVE Environment/Ministry Atrium/Create or Refresh Scene")]
        public static void CreateOrRefreshScene() => PveIsolatedSceneBuilder.CreateOrRefresh(Config);

        [MenuItem("PVE Environment/Ministry Atrium/Validate Scene")]
        public static void ValidateScene() => PveIsolatedSceneBuilder.Validate(Config);

        [MenuItem("PVE Environment/Ministry Atrium/Capture Preview")]
        public static void CapturePreview() => PveIsolatedSceneBuilder.CapturePreview(Config);
    }
}
#endif
