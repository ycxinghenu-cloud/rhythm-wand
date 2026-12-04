#if UNITY_EDITOR
using System;
using System.IO;
using PveEnvironment.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class PveNotesBuild
    {
        [MenuItem("MusicGame/Build Integrated PVE Notes")]
        public static void Build()
        {
            BrowserControlChecks.Run(false);
            ShrinkingNoteChecks.Run(false);
            ScoringIntegrationChecks.CheckHostLifecycle();
            PveNotesChecks.Run();
            CalibratedScreenAimChecks.Run();
            NaturalWandChecks.Run();
            PveBattleSdfSetup.EnsureResources();
            PveCombatVfxSetup.Prepare();
            PlayerSettings.productName="Rhythm Wand - Integrated Notes";
            PlayerSettings.companyName="RhythmWand";
            PlayerSettings.runInBackground=true;
            PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=900;
            PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=true;
            EditorBuildSettings.scenes=Array.ConvertAll(PveViewModeSetup.ScenePaths,s=>new EditorBuildSettingsScene(s,true));
            var path=Path.GetFullPath("../Build/BrowserControl/RhythmWand.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=PveViewModeSetup.ScenePaths,locationPathName=path,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.None});
            if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Integrated build failed: "+report.summary.result);
            Debug.Log("INTEGRATION BUILD PASS: "+path);
        }
    }
}
#endif
