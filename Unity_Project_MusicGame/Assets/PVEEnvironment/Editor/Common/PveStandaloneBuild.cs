#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PveEnvironment.Editor
{
    public static class PveStandaloneBuild
    {
        [MenuItem("PVE Environment/Common/Build Windows Battle")]
        public static void Build()
        {
            PveBattleSdfSetup.EnsureResources();
            PveCombatVfxSetup.Prepare();
            var output = Path.GetFullPath("Builds/Windows/PVEBattle.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            PlayerSettings.productName = "Rhythm Wand - PVE Battle";
            PlayerSettings.companyName = "RhythmWand";
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = PveViewModeSetup.ScenePaths, locationPathName = output,
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("PVE Windows build failed: " + report.summary.result);
            Debug.Log("PVE_WINDOWS_BUILD_SUCCEEDED: " + output);
        }
    }
}
#endif
