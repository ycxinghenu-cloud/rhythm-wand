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
            float bottom=float.PositiveInfinity,top=float.NegativeInfinity;
            foreach(var filter in testRoot.GetComponentsInChildren<MeshFilter>())foreach(var vertex in filter.sharedMesh.vertices) {
                float y=testRoot.InverseTransformPoint(filter.transform.TransformPoint(vertex)).y;
                bottom=Mathf.Min(bottom,y);top=Mathf.Max(top,y);
            }
            Require(Mathf.Abs(bottom)<.0001f && Mathf.Abs(top-3.29f)<.0001f,"New wand changed the original visible length or pivot");
            Require(Mathf.Abs(SwordOrbGame.BladeEnd-3.2f)<.0001f,"Appearance changed the gameplay reach");
            testRoot.rotation=Quaternion.Euler(45,60,90);
            basePoint=testRoot.Find("Handle").TransformPoint(new Vector3(0,-.5f,0));
            if(Vector3.Distance(basePoint,pivot)>.001f)throw new Exception("Handle base moved while rotating");
        } finally { UnityEngine.Object.DestroyImmediate(testRoot.gameObject); }
        Debug.Log("GYRO_TESTS_PASS: coordinate axes, calibration and wraparound");
        TestOrbs();
        TestWandMotion();
        TestCircleProgress();
        TestRingSequence();
        TestLayout();
    }
    static void TestCircleProgress()
    {
        foreach(float tilt in new[]{0f,25f,55f})foreach(int sign in new[]{-1,1}) {
            var circle=new CircleProgress();int awards=0;
            var view=Quaternion.Euler(12,30,5);
            for(int swept=0;swept<=360;swept+=3) {
                var rotation=view*Quaternion.AngleAxis(sign*swept,Vector3.forward)*Quaternion.Euler(tilt,10,5);
                if(circle.SampleRotation(rotation,view))awards++;
                if(swept<180)Require(!circle.Completed,"Physical arc passed too early");
                else Require(circle.Completed,"Physical half circle was not accepted");
            }
            Require(awards==1,"Ring must score only once");
        }
        var physical=new CircleProgress();
        for(int i=0;i<=360;i+=3)physical.SampleRotation(Quaternion.AngleAxis(i,Vector3.up),Quaternion.identity);
        Require(physical.Degrees<.01f,"Twisting around the blade's own axis counted as a circle");
        for(int i=0;i<=360;i+=3) {
            float r=i*Mathf.Deg2Rad;
            physical.SampleRotation(PhoneGyroDemo.ToUnity(-8*Mathf.Cos(r),8*Mathf.Sin(r),0),Quaternion.identity);
        }
        Require(!physical.Completed && physical.Degrees<20,"Old tilt joystick input was still amplified into a circle");
        physical.Reset();physical.SampleRotation(Quaternion.identity,Quaternion.identity);
        for(int i=0;i<=360;i+=3)
            physical.SampleRotation(Quaternion.AngleAxis(i,Vector3.forward)*Quaternion.Euler(89,0,0),Quaternion.identity);
        physical.SampleRotation(Quaternion.AngleAxis(90,Vector3.forward),Quaternion.identity);
        Require(physical.Degrees<.01f,"Nearly end-on blade or its reappearance manufactured progress");
        var lap=new CircleProgress();
        for(int i=0;i<=179;i++)lap.Sample(i,true);
        Require(!lap.Completed,"Less than half a circle was accepted");
        Require(lap.Sample(180,true),"Exactly half a circle was rejected");
        lap.Reset();lap.Sample(90,true);
        for(int i=0;i<50;i++){lap.Sample(60,true);lap.Sample(90,true);}
        Require(!lap.Completed && Mathf.Abs(lap.Degrees-30)<.01f,"Repeated arc earned duplicate progress");
        lap.Sample(-90,true);Require(Mathf.Abs(lap.Degrees-30)<.01f,"Large jump earned progress");
        lap.BreakStroke();lap.Sample(45,true);Require(Mathf.Abs(lap.Degrees-30)<.01f,"Resume manufactured progress");
        lap.Reset();
        for(int i=0;i<=120;i+=5)lap.Sample(i,true);
        lap.Sample(110,true);lap.Sample(115,true);lap.Sample(120,true);
        lap.Sample(0,false);lap.Sample(120,true);
        for(int i=125;i<=220;i+=5)lap.Sample(i,true);
        Require(lap.Completed,"Hesitation or neutral lost legitimate progress");
        lap.Reset();
        for(int i=0;i<=220;i+=5)lap.Sample(Mathf.Repeat(179-i,360),true);
        Require(lap.Completed,"Wraparound blocked the last quadrant");
        Debug.Log("CIRCLE_TESTS_PASS: physical blade arcs, both directions, view frame, 180-degree threshold, no tilt amplification, axial twist, end-on guard, reversal, gaps, wrap, one award");
    }
    static void TestRingSequence()
    {
        var s=new RingSequence();s.Reset();
        s.Tick(14,2);Require(!s.CanSpawnOrbs && s.Current==RingSequence.Phase.Clearing,"Orbs did not stop before ring");
        s.Tick(4,1);Require(s.Current==RingSequence.Phase.Clearing,"Ring overlapped an existing orb");
        s.Tick(.01f,0);Require(s.Current==RingSequence.Phase.Ring && Mathf.Abs(s.RingDepth-23.583333f)<.001f,"Ring must start farther away");
        float startDepth=s.RingDepth;
        s.Tick(1,0);float depth=s.RingDepth;
        Require(Mathf.Abs((startDepth-depth)-2*(9f-.25f)/3f)<.001f,"Ring speed was not doubled");
        s.Tick(1,0);Require(s.RingDepth<depth && s.RingDepth>.25f,"Ring did not approach");
        s.Tick(1,0);Require(s.RingDepth>.25f,"Ring arrived within the old three-second approach");
        s.Tick(1,0);Require(Mathf.Abs(s.RingDepth-.25f)<.001f,"Ring did not reach blade plane");
        s.Tick(.99f,0);Require(s.Current==RingSequence.Phase.Ring,"Gesture window is shorter than five seconds");
        s.Tick(.02f,0);Require(s.CanSpawnOrbs && s.Elapsed==0,"Five-second timeout did not resume orbs immediately");
        s.Tick(1,0);s.CompleteRing();
        Require(s.CanSpawnOrbs && s.Elapsed==1,"Late gesture revived an expired ring or restarted the orb round");
        foreach(float completionTime in new[]{.1f,4.5f,4.99f}) {
            s.Reset(true);s.Tick(.01f,0);s.Tick(completionTime,0);s.CompleteRing();
            Require(s.CanSpawnOrbs && s.Elapsed==0,"Successful ring did not continue immediately");
            s.Tick(1,0);s.CompleteRing();Require(s.Elapsed==1,"Repeated completion restarted the orb round");
        }
        s.Reset();s.Tick(30,0,false);Require(s.CanSpawnOrbs,"Orbs-only test isolation failed");
        s.RequestRing();s.Tick(.01f,0);s.Tick(0,0);Require(s.Elapsed==0,"Paused game consumed gesture time");
        // A perspective camera projects an approaching ring larger than a distant one.
        var cameraObject=new GameObject("Perspective regression");
        try {
            var camera=cameraObject.AddComponent<Camera>();camera.orthographic=false;
            camera.transform.position=new Vector3(0,0,-12.5f);camera.fieldOfView=36;
            float far=camera.WorldToViewportPoint(new Vector3(3.2f,0,RingSequence.FarDepth)).x-.5f;
            float near=camera.WorldToViewportPoint(new Vector3(3.2f,0,.25f)).x-.5f;
            Require(near>far*1.5f,"Approach is not visually enlarged");
        } finally { UnityEngine.Object.DestroyImmediate(cameraObject); }
        Debug.Log("RING_SEQUENCE_TESTS_PASS: drain, doubled speed with four-second far-to-near approach, five-second window, immediate early/late success and timeout, pause, perspective");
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
        foreach(float radius in new[]{2.3f,2.55f,2.65f,2.95f})for(int angle=0;angle<360;angle+=5) {
            var target=SwordOrbGame.TargetOffset(angle,radius);
            Require(target.magnitude>=.8f && target.magnitude<3.12f,"Orb outside the blade's comfortable reach");
            Require(Vector3.Angle(Vector3.up,target)<61,"Orb requires an excessive tilt below the handle");
            var aim=Quaternion.FromToRotation(Vector3.up,target.normalized);
            Require(SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,aim,aim,target,target,.01f),"Target needs extra translation or hit assistance to be reached");
        }
        foreach(int angle in new[]{225,315}) {
            var target=SwordOrbGame.TargetOffset(angle,2.65f);
            Require(target.y>.8f && Vector3.Angle(Vector3.up,target)<60,"Lower-left/right target still requires a downward wrist turn");
        }
        var left=Quaternion.Euler(0,0,-60);var right=Quaternion.Euler(0,0,60);
        if(!SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,left,right,Vector3.up*2.7f,Vector3.up*2.7f,.44f))throw new Exception("Fast slash tunneled through orb");
        if(SwordOrbGame.SweptContact(Vector3.zero,Vector3.zero,Quaternion.identity,Quaternion.identity,Vector3.right*5,Vector3.right*5,.44f))throw new Exception("Distant orb hit");
        if(!SwordOrbGame.CanScore(1.39f,1.4f,.2f) || !SwordOrbGame.CanScore(-1.39f,1.4f,0) ||
           SwordOrbGame.CanScore(1.5f,1.4f,0) || SwordOrbGame.CanScore(0,1.4f,1) || SwordOrbGame.CanScore(0,1.4f,100))throw new Exception("Timing or forward gesture gate failed");
        Debug.Log("ORB_TESTS_PASS: entire raised ellipse reachable without translation, comfortable lower-left/right, swept collision, no distant hit, time window and forward gate");
    }
    static void TestLayout()
    {
        var cameraObject=new GameObject("Layout regression");
        var handleObject=new GameObject("Layout handle");
        try {
            var camera=cameraObject.AddComponent<Camera>();
            PhoneGyroDemo.ConfigureSword(handleObject.transform);
            var rest=handleObject.transform.position;
            var fieldCenter=SwordOrbGame.FieldCenter(rest);
            Require(Vector3.Distance(fieldCenter,new Vector3(0,-1.5f,0))<.001f,"Field moved with the lowered handle");
            foreach(var size in new[]{new Vector2(1600,1000),new Vector2(1280,720),new Vector2(2560,1080),new Vector2(900,1200)}) {
                float uiScale=Mathf.Clamp(size.y/900,.8f,1.6f), panel=Mathf.Min(360*uiScale,size.x*.36f);
                var viewport=new Rect(panel/size.x,110*uiScale/size.y,1-panel/size.x,1-290*uiScale/size.y);
                SwordOrbGame.FrameCamera(camera,rest,viewport,size.x/size.y);
                float handleY=camera.WorldToViewportPoint(rest).y;
                Require(handleY>.3f && handleY<.45f,"Handle is not in the lower-middle of the playable viewport");
                var center=camera.WorldToViewportPoint(fieldCenter);
                Require(Mathf.Abs(center.x-.5f)<.001f && Mathf.Abs(center.y-.5f)<.001f,"The whole field shifted down with the handle");
                // Include the line's thickness; check the whole circle, not just its center.
                foreach(float depth in new[]{RingSequence.NearDepth,3f,RingSequence.FarDepth})for(int angle=0;angle<360;angle+=5) {
                    float a=angle*Mathf.Deg2Rad;
                    var point=fieldCenter+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*(SwordOrbGame.BladeEnd+.06f)+Vector3.forward*depth;
                    var v=camera.WorldToViewportPoint(point);
                    Require(v.z>0 && v.x>.02f && v.x<.98f && v.y>.02f && v.y<.98f,"Ring clipped by screen edge or UI");
                }
                foreach(float depth in new[]{0f,3.9f})for(int angle=0;angle<360;angle+=5) {
                    var target=rest+SwordOrbGame.TargetOffset(angle,2.95f)+Vector3.forward*depth;
                    foreach(var edge in new[]{Vector3.up,Vector3.down,Vector3.left,Vector3.right}) {
                        var v=camera.WorldToViewportPoint(target+edge*.34f);
                        Require(v.x>0 && v.x<1 && v.y>0 && v.y<1,"Orb clipped during approach");
                    }
                }
            }
        } finally { UnityEngine.Object.DestroyImmediate(cameraObject);UnityEngine.Object.DestroyImmediate(handleObject); }
        Debug.Log("LAYOUT_TESTS_PASS: fixed centered field, independently lowered handle, full ring including stroke at near/far depths, complete orb bounds, wide/windowed/portrait viewports");
    }
    static void Check(Quaternion a,Quaternion b,string label) { if(Quaternion.Angle(a,b)>.05f)throw new Exception("Gyro test failed: "+label); }
    public static void ExportLayoutPreviews()
    {
        // Run in a separate batch editor; this preview scene is never saved.
        if(!Application.isBatchMode)throw new InvalidOperationException("Layout previews require a separate batch editor.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var stick=PhoneGyroDemo.MakeWorld();PhoneGyroDemo.ConfigureSword(stick);
        var camera=Camera.main;
        SwordOrbGame.FrameCamera(camera,stick.position,new Rect(0,0,1,1),1.75f);
        var fieldCenter=SwordOrbGame.FieldCenter(stick.position);
        GameObject.Find("Floor").transform.position=fieldCenter+Vector3.down*4.1f;
        var material=new Material(Resources.Load<Shader>("OrbGlow")){color=new Color(.25f,1,.95f)};
        var targets=new GameObject("Possible targets");
        for(int angle=0;angle<360;angle+=30) {
            var ball=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.SetParent(targets.transform);
            ball.transform.position=stick.position+SwordOrbGame.TargetOffset(angle,Mathf.Sin(angle*Mathf.Deg2Rad)<-.15f?2.5f:2.75f);
            ball.transform.localScale=Vector3.one*.68f;
            ball.GetComponent<Renderer>().sharedMaterial=material;
        }
        SaveCameraPreview(camera,"Logs/layout-orbs.png");
        targets.SetActive(false);
        var ring=new GameObject("Incoming circle challenge").AddComponent<LineRenderer>();
        ring.sharedMaterial=new Material(material){color=new Color(1,.65f,.16f)};
        ring.widthMultiplier=.095f;ring.positionCount=97;
        for(int i=0;i<97;i++)ring.SetPosition(i,fieldCenter+new Vector3(Mathf.Cos(i*2*Mathf.PI/96),Mathf.Sin(i*2*Mathf.PI/96),0)*SwordOrbGame.BladeEnd+Vector3.forward*.25f);
        SaveCameraPreview(camera,"Logs/layout-ring.png");
        ring.gameObject.SetActive(false);GameObject.Find("Floor").SetActive(false);
        stick.rotation=Quaternion.Euler(10,32,-28);
        var bounds=new Bounds(stick.position,Vector3.zero);
        foreach(var renderer in stick.GetComponentsInChildren<Renderer>())bounds.Encapsulate(renderer.bounds);
        camera.transform.position=bounds.center+Vector3.back*8;
        camera.transform.rotation=Quaternion.identity;camera.fieldOfView=26;
        SaveCameraPreview(camera,"Logs/wooden-wand-detail.png");
        Debug.Log("LAYOUT_PREVIEWS_PASS: static target envelope and full near ring; no scene saved");
    }
    static void SaveCameraPreview(Camera camera,string path)
    {
        var target=new RenderTexture(1260,720,24){antiAliasing=4};
        var pixels=new Texture2D(1260,720,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try {
            camera.targetTexture=target;camera.Render();RenderTexture.active=target;
            pixels.ReadPixels(new Rect(0,0,1260,720),0,0);pixels.Apply();
            System.IO.Directory.CreateDirectory("Logs");System.IO.File.WriteAllBytes(path,pixels.EncodeToPNG());
        } finally {
            camera.targetTexture=null;RenderTexture.active=previous;target.Release();
            UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(pixels);
        }
    }
    [MenuItem("Phone Gyro/Build Windows demo")]
    public static void BuildWindows()
    {
        SelfTest();
        PlayerSettings.defaultScreenWidth=1600;PlayerSettings.defaultScreenHeight=1000;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/Scenes/PhoneGyro.unity"},locationPathName="Build/PhoneGyro.exe",
            target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
        });
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed: "+report.summary.result);
        Debug.Log("GYRO_BUILD_PASS");
    }
}
