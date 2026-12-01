#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace PveEnvironment.Editor
{
    public static class PveBattleSdfSetup
    {
        private const string FontPath = "Assets/PVEEnvironment/Resources/BattleFonts/CinzelDecorative-Bold-SDF.asset";

        // Unity imports .unitypackage asynchronously. Start validation only after the import completes.
        public static void PrepareAndValidate()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") != null && Shader.Find("TextMeshPro/Mobile/Distance Field") != null)
            {
                PveBattleNavigationValidation.Run();
                return;
            }
            AssetDatabase.importPackageCompleted += ImportCompleted;
            AssetDatabase.importPackageFailed += ImportFailed;
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
            AssetDatabase.ImportPackage(Path.Combine(package.resolvedPath, "Package Resources/TMP Essential Resources.unitypackage"), false);
        }

        private static void ImportCompleted(string packageName)
        {
            AssetDatabase.importPackageCompleted -= ImportCompleted;
            AssetDatabase.importPackageFailed -= ImportFailed;
            EditorApplication.delayCall += PveBattleNavigationValidation.Run;
        }

        private static void ImportFailed(string packageName, string error)
        {
            Debug.LogError("TMP resource import failed: " + error);
            EditorApplication.Exit(1);
        }

        [MenuItem("PVE Environment/Common/Prepare Crisp HUD Font")]
        public static void EnsureResources()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") == null || Shader.Find("TextMeshPro/Mobile/Distance Field") == null)
                throw new InvalidOperationException("Import TMP Essential Resources first (Window > TextMeshPro > Import TMP Essential Resources).");

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/PVEEnvironment/Resources/BattleFonts/CinzelDecorative-Bold.ttf");
                font = TMP_FontAsset.CreateFontAsset(source, 96, 12, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
                if (font == null) throw new InvalidOperationException("Unable to generate Cinzel Decorative SDF.");
                font.name = "CinzelDecorative-Bold-SDF";
                var characters = new string(Enumerable.Range(32, 95).Select(c => (char)c).ToArray()) + "\u2026\u25a1";
                font.TryAddCharacters(characters, out string missing);
                foreach (var c in "ROUND SCORECOMBO0123456789")
                    if (!font.HasCharacter(c)) throw new InvalidOperationException("Missing HUD glyph: " + c);
                // Bake once in the Editor, with no runtime atlas population or build-time clearing.
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                font.material.name = "CinzelDecorative-Bold-SDF Material";
                font.material.SetFloat("_OutlineWidth", 0);
                font.material.SetFloat("_OutlineSoftness", 0);
                font.material.DisableKeyword("UNDERLAY_ON");
                font.material.DisableKeyword("UNDERLAY_INNER");
                AssetDatabase.CreateAsset(font, FontPath);
                foreach (var atlas in font.atlasTextures)
                {
                    atlas.name = "CinzelDecorative-Bold-SDF Atlas";
                    atlas.filterMode = FilterMode.Bilinear;
                    atlas.wrapMode = TextureWrapMode.Clamp;
                    AssetDatabase.AddObjectToAsset(atlas, font);
                }
                AssetDatabase.AddObjectToAsset(font.material, font);
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(FontPath);
            }
            if (font.material == null || font.material.shader == null || ShaderUtil.ShaderHasError(font.material.shader) || font.atlasTexture.width < 1024)
                throw new InvalidOperationException("Invalid HUD font atlas or shader.");
            Debug.Log("PVE_SDF_FONT_READY: Cinzel Decorative Bold, 96-point SDF, 1024 atlas, static baked glyphs.");
        }
    }
}
#endif
