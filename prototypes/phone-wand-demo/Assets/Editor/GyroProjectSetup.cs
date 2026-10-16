using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEditor.Build.Reporting;

public static class GyroProjectSetup
{
    [MenuItem("Phone Gyro/Create demo scene")]
    public static void CreateScene()
    {
        System.IO.Directory.CreateDirectory("Assets/Scenes");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var demo=new GameObject("Phone Gyro Receiver").AddComponent<PhoneGyroDemo>();
        demo.stick=PhoneGyroDemo.MakeWorld();
        // Persist generated materials so the scene also displays correctly before Play.
        System.IO.Directory.CreateDirectory("Assets/Materials");
        foreach(var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) {
            var path="Assets/Materials/"+renderer.gameObject.name+".mat";
            if(AssetDatabase.LoadAssetAtPath<Material>(path))AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(renderer.sharedMaterial,path);
        }
        EditorSceneManager.SaveScene(scene,"Assets/Scenes/PhoneGyro.unity");
        EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/Scenes/PhoneGyro.unity",true)};
        PlayerSettings.companyName="CourseProject";PlayerSettings.productName="Phone Gyro Stick";
        PlayerSettings.defaultScreenWidth=1280;PlayerSettings.defaultScreenHeight=800;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        PlayerSettings.runInBackground=true;
        PlayerSettings.insecureHttpOption=InsecureHttpOption.AlwaysAllowed;
        AssetDatabase.SaveAssets();
        SelfTest();
    }
    public static void SelfTest()
    {
        Check(PhoneGyroDemo.ToUnity(0,0,0),Quaternion.identity,"identity");
        Check(PhoneGyroDemo.ToUnity(90,0,0),Quaternion.AngleAxis(90,Vector3.forward),"Z");
        Check(PhoneGyroDemo.ToUnity(0,90,0),Quaternion.AngleAxis(-90,Vector3.right),"X reflection");
        Check(PhoneGyroDemo.ToUnity(0,0,90),Quaternion.AngleAxis(-90,Vector3.up),"Y reflection");
        var q=PhoneGyroDemo.ToUnity(123,65,-35);
        Check(Quaternion.Inverse(q)*q,Quaternion.identity,"calibration");
        Check(PhoneGyroDemo.ToUnity(360,25,10),PhoneGyroDemo.ToUnity(0,25,10),"wrap");
        var testRoot=new GameObject("Pivot test").transform;
        try {
            PhoneGyroDemo.ConfigureSword(testRoot);
            var pivot=testRoot.position;
            var basePoint=testRoot.Find("Handle").TransformPoint(new Vector3(0,-.5f,0));
            if(Vector3.Distance(basePoint,pivot)>.001f)throw new Exception("Handle base is not pivot");
            testRoot.rotation=Quaternion.Euler(45,60,90);
            basePoint=testRoot.Find("Handle").TransformPoint(new Vector3(0,-.5f,0));
            if(Vector3.Distance(basePoint,pivot)>.001f)throw new Exception("Handle base moved while rotating");
        } finally { UnityEngine.Object.DestroyImmediate(testRoot.gameObject); }
        Debug.Log("GYRO_TESTS_PASS: coordinate axes, calibration and wraparound");
        TestOrbs();
        TestWandMotion();
    }
    static void TestWandMotion()
    {
        const float dt = 1f/60;
        var motion = new WandMotion();
        for(int i=0;i<120;i++) {
            motion.Sample(Quaternion.identity,new Vector3(.03f,.03f,.03f),true,dt);motion.Step(dt,true);
        }
        Require(motion.Offset.magnitude<.001f && !motion.IsSwinging,"Resting noise moved the wand");
        for(int i=0;i<18;i++) {
            motion.Sample(Quaternion.identity,new Vector3(6,0,0),true,dt);motion.Step(dt,true);
        }
        Require(motion.Offset.x>.1f && motion.IsSwinging,"Rightward translation without rotation failed");
        for(int i=0;i<240;i++) {
            motion.Sample(Quaternion.identity,Vector3.zero,true,dt);motion.Step(dt,true);
        }
        Require(motion.Offset.magnitude<.001f && !motion.IsSwinging,"Release did not return to rest");
        foreach(float sign in new[]{-1f,1f}) {
            motion.Reset();
            for(int i=0;i<24;i++) { motion.Sample(Quaternion.identity,Vector3.up*(.6f*sign),true,dt);motion.Step(dt,true); }
            Require(motion.Offset.y*sign>.055f,"Small vertical motion was lost");
            Require(Mathf.Abs(motion.Offset.x)+Mathf.Abs(motion.Offset.z)<.001f,"Vertical input leaked into other axes");
        }
        motion.Reset();motion.Sample(Quaternion.identity,Vector3.zero,false,dt);motion.Step(dt,true);
        for(int i=1;i<=20;i++) {
            motion.Sample(Quaternion.AngleAxis(-i*3,Vector3.forward),Vector3.zero,false,dt);motion.Step(dt,true);
        }
        Require(motion.Offset.x>.1f,"Orientation-only fallback failed");
        motion.Reset();
        for(int i=0;i<600;i++) {
            motion.Sample(Quaternion.identity,new Vector3(100,100,-100),true,dt);motion.Step(dt,true);
            var p=motion.Offset;var lim=motion.limits;
            Require(new Vector3(p.x/lim.x,p.y/lim.y,p.z/lim.z).sqrMagnitude<=1.001f,"Wand escaped bounds");
        }
        for(int i=0;i<240;i++)motion.Step(dt,false);
        Require(motion.Offset.magnitude<.001f && !motion.IsSwinging,"Disconnect did not return safely");
        motion.Reset();motion.Sample(Quaternion.Euler(80,60,90),Vector3.one*15,true,dt);motion.Step(dt,true);
        Require(motion.Offset.magnitude<.001f && !motion.IsSwinging,"Calibration/first sample manufactured a swing");
        var q=Quaternion.AngleAxis(90,Vector3.forward);
        Require(Vector3.Distance(WandMotion.ToGameAcceleration(q,Vector3.right),Vector3.up)<.001f,"Acceleration frame conversion failed");
        Require(WandMotion.ToGameAcceleration(Quaternion.identity,Vector3.back).z>.9f,"Forward push sign failed");
        Vector3 reference=Vector3.zero;
        foreach(int fps in new[]{30,60,120}) {
            motion.Reset();float h=1f/fps;
            for(int i=0;i<fps;i++) {motion.Sample(Quaternion.identity,Vector3.right*6,true,h);motion.Step(h,true);}
            if(fps==30)reference=motion.Offset;
            else Require(Vector3.Distance(reference,motion.Offset)<.025f,"Movement varies excessively with frame rate");
        }
        Debug.Log("WAND_TESTS_PASS: rest, translation, rotation fallback, bounds, return, disconnect, calibration, axes, 30/60/120 fps");
    }
    static void Require(bool condition,string message) { if(!condition)throw new Exception(message); }
    static void TestOrbs()
    {
        for(int angle=0;angle<360;angle+=5) {
            var target=SwordOrbGame.TargetOffset(angle,2.75f);
            if(target.magnitude<2.3f || target.magnitude>3.2f)throw new Exception("Orb outside reachable full circle");
            var aim=Quaternion.FromToRotation(Vector3.up,target.normalized);
            if(!SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,aim,aim,target,target,.44f))throw new Exception("Reachable target rejected");
        }
        var left=Quaternion.Euler(0,0,-60);var right=Quaternion.Euler(0,0,60);
        if(!SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,left,right,Vector3.up*2.7f,Vector3.up*2.7f,.44f))throw new Exception("Fast slash tunneled through orb");
        if(SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,Quaternion.identity,Quaternion.identity,Vector3.right*5,Vector3.right*5,.44f))throw new Exception("Distant orb hit");
        if(!SwordOrbGame.CanScore(1.39f,1.4f,.2f) || !SwordOrbGame.CanScore(-1.39f,1.4f,0) ||
           SwordOrbGame.CanScore(1.5f,1.4f,0) || SwordOrbGame.CanScore(0,1.4f,1) || SwordOrbGame.CanScore(0,1.4f,100))throw new Exception("Timing or forward gesture gate failed");
        Debug.Log("ORB_TESTS_PASS: reachable arc, swept collision, no distant hit, time window and forward gate");
    }
    static void Check(Quaternion a,Quaternion b,string label) { if(Quaternion.Angle(a,b)>.05f)throw new Exception("Gyro test failed: "+label); }
    [MenuItem("Phone Gyro/Build Windows demo")]
    public static void BuildWindows()
    {
        SelfTest();
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/Scenes/PhoneGyro.unity"},locationPathName="Build/PhoneGyro.exe",
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
        });
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed: "+report.summary.result);
        Debug.Log("GYRO_BUILD_PASS");
    }
}
