#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace PveEnvironment.Editor
{
    public static class PveCombatVfxSetup
    {
        [MenuItem("PVE Environment/Common/Prepare Combat VFX")]
        public static void Prepare()
        {
            AssetDatabase.Refresh();
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            foreach (var name in new[] { "PVE_Player1VFX", "PVE_Player2VFX" })
            {
                bool exists = false;
                for (int i = 0; i < layers.arraySize; i++)
                    if (layers.GetArrayElementAtIndex(i).stringValue == name) exists = true;
                if (exists) continue;
                bool added = false;
                for (int i = 8; i < 32; i++)
                {
                    var layer = layers.GetArrayElementAtIndex(i);
                    if (!string.IsNullOrEmpty(layer.stringValue)) continue;
                    layer.stringValue = name; added = true; break;
                }
                if (!added) throw new InvalidOperationException("Two free player rendering layers are required.");
            }
            tags.ApplyModifiedPropertiesWithoutUndo();

            // Runtime materials use Shader.Find: retain these shaders in native builds.
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var shaders = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (var name in new[] { "FireAdditive", "SoftAlpha", "ShieldFresnel", "ScreenEllipseVignette" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/GameplayVFX/Shaders/" + name + ".shader");
                if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Invalid VFX shader: " + name);
                bool exists = false;
                for (int i = 0; i < shaders.arraySize; i++)
                    if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader) exists = true;
                if (!exists) { shaders.arraySize++; shaders.GetArrayElementAtIndex(shaders.arraySize - 1).objectReferenceValue = shader; }
            }
            graphics.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("PVE_COMBAT_VFX_PREPARED");
        }
    }
}
#endif
