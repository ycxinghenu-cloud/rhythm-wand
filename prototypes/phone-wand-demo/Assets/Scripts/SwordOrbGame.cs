using System.Collections.Generic;
using UnityEngine;

// Beginner practice: phone orientation plus a bounded, moving virtual handle.
// LateUpdate runs after PhoneGyroDemo has applied the latest phone pose.
public class SwordOrbGame : MonoBehaviour
{
    public Vector2 orbSpeedRange=new Vector2(2.4f,2.8f);
    public Vector2 spawnIntervalRange=new Vector2(1.75f,2.5f);
    [Min(1)] public float approachDistance=3.9f;
    [Range(.2f,2)] public float hitWindow=1.6f;
    [Range(.1f,.6f)] public float orbRadius=.34f;
    [Min(0)] public float minimumForwardSpeed=.035f;
    [Range(0,.5f)] public float hitAssistance=.22f;
    public int Score { get; private set; }
    public int Hits { get; private set; }
    public int Misses { get; private set; }
    public const float BladeEnd=3.2f;
    const float BladeStart=.5f, BladeRadius=.14f;
    const float SwingGrace=.6f;
    const float RingSuccessSeconds=.65f;
    const float CameraDistance=12.5f, FieldCenterHeight=1.25f;
    PhoneGyroDemo receiver;
    Transform sword;
    readonly List<Orb> orbs=new List<Orb>();
    readonly List<Fragment> fragments=new List<Fragment>();
    readonly List<Material> materials=new List<Material>();
    Material ballMaterial, guideMaterial, fragmentMaterial;
    Transform visualRoot;
    Quaternion previousRotation;
    Vector3 previousPivot;
    float clock, nextSpawn, lastForward=-100, messageUntil;
    int calibration=-1, spawnIndex;
    bool wasActive, paused;
    bool automaticRings=true;
    readonly RingSequence sequence=new RingSequence();
    readonly CircleProgress circle = new CircleProgress();
    LineRenderer incomingRing;
    Material ringMaterial;
    int ringsPassed, ringsMissed, lastCirclePose;
    bool ringArrived;
    float ringSuccessUntil;
    Camera gameCamera;
    string message="";
    class Orb { public Transform body, marker; public Vector3 target; public float arrival, speed; public bool lower; }
    class Fragment { public Transform body; public Vector3 velocity; public float remaining, lifetime; public Vector3 scale; }

    void Start()
    {
        receiver=GetComponent<PhoneGyroDemo>();sword=receiver.stick;
        automaticRings=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-orbsOnly")<0;
        visualRoot=new GameObject("Orb practice visuals").transform;
        ballMaterial=Material(new Color(.25f,1,.95f));
        guideMaterial=Material(new Color(.12f,.38f,.48f));
        fragmentMaterial=Material(new Color(1,.85f,.3f));
        ringMaterial=Material(new Color(1,.65f,.16f));
        // The field stays centered; only the handle rests below its center.
        gameCamera=Camera.main;
        var fieldCenter=FieldCenter(receiver.RestPosition);
        var floor=GameObject.Find("Floor");if(floor)floor.transform.position=fieldCenter+Vector3.down*4.1f;
        var arc=new GameObject("Reachable full circle").AddComponent<LineRenderer>();
        arc.transform.SetParent(visualRoot);arc.sharedMaterial=guideMaterial;arc.widthMultiplier=.018f;
        arc.positionCount=65;
        for(int i=0;i<65;i++)arc.SetPosition(i,fieldCenter+new Vector3(Mathf.Cos(i*2*Mathf.PI/64),Mathf.Sin(i*2*Mathf.PI/64),0)*BladeEnd+Vector3.forward*.25f);
        incomingRing=new GameObject("Incoming circle challenge").AddComponent<LineRenderer>();
        incomingRing.transform.SetParent(visualRoot);incomingRing.sharedMaterial=ringMaterial;
        incomingRing.widthMultiplier=.095f;incomingRing.positionCount=97;
        // Radius matches the longest blade judgement line, not the orb radius.
        incomingRing.useWorldSpace=false;
        for(int i=0;i<97;i++)incomingRing.SetPosition(i,new Vector3(Mathf.Cos(i*2*Mathf.PI/96),Mathf.Sin(i*2*Mathf.PI/96),0)*BladeEnd);
        ResetRound();
        Debug.Log("WAND_PRESENTATION perspective=true translation=xyz ringRadius=3.2 layout=centered-field-lower-handle");
    }
    Material Material(Color color)
    {
        var material=new Material(Resources.Load<Shader>("OrbGlow"));material.color=color;materials.Add(material);return material;
    }
    Transform Sphere(string name,Vector3 point,float radius,Material material)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name=name;
        go.transform.SetParent(visualRoot);go.transform.position=point;go.transform.localScale=Vector3.one*radius*2;
        Destroy(go.GetComponent<Collider>());go.GetComponent<Renderer>().sharedMaterial=material;return go.transform;
    }
    public static Vector3 TargetOffset(float degrees,float radius)
    {
        // A raised, flattened ellipse makes its lower half reachable without turning
        // the blade below the handle. Even the highest/widest target is inside 3.2.
        float spread=Mathf.Clamp01(radius/2.95f), angle=degrees*Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle)*2.4f*spread,1.75f+Mathf.Sin(angle)*.95f*spread,.25f);
    }
    public static Vector3 FieldCenter(Vector3 handleRest) => handleRest+Vector3.up*FieldCenterHeight;
    public static void FrameCamera(Camera camera,Vector3 handleRest,Rect viewport,float screenAspect)
    {
        camera.transform.position=FieldCenter(handleRest)+Vector3.back*CameraDistance;
        camera.transform.rotation=Quaternion.identity;camera.orthographic=false;
        camera.rect=viewport;
        camera.aspect=Mathf.Max(.1f,screenAspect*viewport.width/Mathf.Max(.01f,viewport.height));
        // Include the complete ring and its line thickness above the bottom UI.
        float halfHeight=Mathf.Max(4f,4f/camera.aspect);
        camera.fieldOfView=2*Mathf.Atan(halfHeight/CameraDistance)*Mathf.Rad2Deg;
    }
    void SpawnOrb()
    {
        // First target is overhead, then sample all around the raised ellipse.
        float angle=spawnIndex++==0 ? 90 : Random.Range(0f,360f);
        // Lower targets sit slightly nearer the handle and receive a wider hit margin.
        bool lower=Mathf.Sin(angle*Mathf.Deg2Rad)<-.15f;
        var target=receiver.RestPosition+TargetOffset(angle,lower?Random.Range(2.3f,2.65f):Random.Range(2.55f,2.95f));
        float speed=SampleRange(orbSpeedRange);
        var orb=new Orb { target=target,arrival=clock+approachDistance/speed,speed=speed,lower=lower };
        orb.body=Sphere("Incoming light orb",target+Vector3.forward*approachDistance,orbRadius,ballMaterial);
        orb.marker=Sphere("Aim here",target,.07f,guideMaterial);
        orbs.Add(orb);
        var offset=target-receiver.RestPosition;
        Debug.Log($"ORB_SPAWN time={clock:F2} count={orbs.Count} angle={angle:F1} x={offset.x:F3} y={offset.y:F3} z={offset.z:F3} lower={lower}");
    }
    public void ResetRound()
    {
        foreach(var orb in orbs){Destroy(orb.body.gameObject);Destroy(orb.marker.gameObject);}orbs.Clear();
        foreach(var part in fragments)Destroy(part.body.gameObject);fragments.Clear();
        Score=Hits=Misses=spawnIndex=ringsPassed=ringsMissed=0;clock=0;nextSpawn=SampleRange(spawnIntervalRange);lastForward=-100;
        wasActive=false;message="";paused=false;circle.Reset();
        bool ringFirst=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-circleChallenge")>=0;
        sequence.Reset(ringFirst);incomingRing.enabled=false;ringSuccessUntil=0;
        if(sequence.CanSpawnOrbs)SpawnOrb();
    }
    void LateUpdate()
    {
        if(!sword)return;
        if(gameCamera) {
            float panel=receiver.PanelWidth/Screen.width;
            float bottom=110*receiver.UiScale/Screen.height,top=180*receiver.UiScale/Screen.height;
            float playHeight=1-bottom-top;
            FrameCamera(gameCamera,receiver.RestPosition,new Rect(panel,bottom,1-panel,playHeight),Screen.width/(float)Screen.height);
        }
        bool active=receiver.IsTracking&&!paused;
        if(!active || !wasActive || calibration!=receiver.CalibrationVersion) {
            if(calibration!=receiver.CalibrationVersion && !circle.Completed)circle.Reset();
            circle.BreakStroke();
            previousRotation=sword.rotation;previousPivot=sword.position;lastForward=-100;
            calibration=receiver.CalibrationVersion;wasActive=active;
            return; // Reconnection/calibration must not manufacture a slash.
        }
        float dt=Time.deltaTime;if(dt<=0)return;
        clock+=dt;
        // Success feedback is visual only; the next orb is already in flight.
        if(ringSuccessUntil>0 && clock>=ringSuccessUntil) {
            incomingRing.enabled=false;ringSuccessUntil=0;
            Debug.Log($"RING_SUCCESS_VISUAL_END time={clock:F2} enabled={incomingRing.enabled} orbs={orbs.Count}");
        }
        var previousPhase=sequence.Current;
        sequence.Tick(dt,orbs.Count,automaticRings);
        if(previousPhase!=sequence.Current)EnterPhase(previousPhase);
        if(sequence.Current==RingSequence.Phase.Ring) {
            UpdateRing();
            if(sequence.Current==RingSequence.Phase.Ring) {
                UpdateFragments(dt);
                previousRotation=sword.rotation;previousPivot=sword.position;
                return;
            }
            // A successful gesture falls through to spawn the next orb this frame.
        }
        Vector3 oldTip=previousPivot+previousRotation*Vector3.up*BladeEnd;
        Vector3 newTip=sword.position+sword.rotation*Vector3.up*BladeEnd;
        // A real input gesture is required: spring return alone must never award points.
        // Accept lateral and vertical slashes as well as forward thrusts.
        if(receiver.IsSwinging && Vector3.Distance(newTip,oldTip)/dt>=minimumForwardSpeed)lastForward=clock;
        if(sequence.CanSpawnOrbs && clock>=nextSpawn){SpawnOrb();nextSpawn=clock+SampleRange(spawnIntervalRange);}
        for(int i=orbs.Count-1;i>=0;i--) {
            var orb=orbs[i];Vector3 oldBall=orb.body.position;
            Vector3 newBall=orb.target+Vector3.forward*(orb.arrival-clock)*orb.speed;
            orb.body.position=newBall;
            float timeError=clock-orb.arrival;
            // Lower-layout targets retain their extra tolerance after being raised.
            float assistance=hitAssistance+(orb.lower?.1f:0);
            if(CanScore(timeError,hitWindow,clock-lastForward) &&
               SweptContact(previousPivot,sword.position,previousRotation,sword.rotation,oldBall,newBall,orbRadius+BladeRadius+assistance)) {
                Score+=100;Hits++;message="命中  +100";messageUntil=clock+1;
                Debug.Log($"ORB_HIT score={Score} hits={Hits}");
                Split(orb.body.position);RemoveOrb(i);
            } else if(timeError>hitWindow) {
                Misses++;message="继续，下一颗！";messageUntil=clock+1;RemoveOrb(i);
                Debug.Log($"ORB_MISS score={Score} misses={Misses}");
            }
        }
        UpdateFragments(dt);
        previousRotation=sword.rotation;previousPivot=sword.position;
    }
    Quaternion ViewRotation => gameCamera ? gameCamera.transform.rotation : Quaternion.identity;
    void EnterPhase(RingSequence.Phase previous)
    {
        if(previous==RingSequence.Phase.Ring) {
            if(circle.Completed) {
                // Keep the ring at its last position and use the exact orb color.
                ringMaterial.color=ballMaterial.color;incomingRing.enabled=true;
                ringSuccessUntil=clock+RingSuccessSeconds;
                Debug.Log($"RING_SUCCESS_VISUAL time={clock:F2} enabled={incomingRing.enabled} color={ColorUtility.ToHtmlStringRGB(incomingRing.sharedMaterial.color)} orbColor={ColorUtility.ToHtmlStringRGB(ballMaterial.color)}");
            } else {
                ringsMissed++;message="挑战结束，继续击球";messageUntil=clock+2;
                incomingRing.enabled=false;ringSuccessUntil=0;
            }
            lastForward=-100;
            Debug.Log($"RING_END time={clock:F2} passed={circle.Completed} degrees={circle.Degrees:F1} orbs={orbs.Count}");
        }
        if(sequence.Current==RingSequence.Phase.Ring) {
            circle.Reset();lastCirclePose=receiver.PoseVersion;ringArrived=false;
            // Seed at the visible entry pose; observing it cannot reset calibration.
            circle.SampleRotation(sword.rotation,ViewRotation);
            incomingRing.enabled=true;ringSuccessUntil=0;
            ringMaterial.color=new Color(1,.65f,.16f);lastForward=-100;
            Debug.Log($"RING_BEGIN time={clock:F2} orbs={orbs.Count} depth={sequence.RingDepth:F2} window={RingSequence.WindowSeconds:F0} required={CircleProgress.RequiredDegrees:F0}");
        } else if(sequence.Current==RingSequence.Phase.Orbs) {
            nextSpawn=clock;
            Debug.Log($"ORBS_RESUME time={clock:F2}");
        }
    }
    void UpdateRing()
    {
        incomingRing.transform.position=FieldCenter(receiver.RestPosition)+Vector3.forward*sequence.RingDepth;
        if(!ringArrived && sequence.Elapsed>=RingSequence.ApproachSeconds) {
            ringArrived=true;Debug.Log($"RING_ARRIVED time={clock:F2} depth={sequence.RingDepth:F2}");
        }
        // Only newly received sensor samples can earn credit, never rendered interpolation.
        if(lastCirclePose==receiver.PoseVersion)return;
        lastCirclePose=receiver.PoseVersion;
        if(receiver.PoseInterval>=.25f)circle.BreakStroke();
        if(circle.SampleRotation(sword.rotation,ViewRotation)) {
            Score+=500;ringsPassed++;message="挑战成功  +500";messageUntil=clock+2;
            Debug.Log($"RING_PASS time={clock:F2} degrees={circle.Degrees:F1} score={Score}");
            sequence.CompleteRing();
            EnterPhase(RingSequence.Phase.Ring);
        }
    }
    public static bool SweptContact(Vector3 pivot0,Vector3 pivot1,Quaternion rotation0,Quaternion rotation1,
                                    Vector3 ball0,Vector3 ball1,float radius)
    {
        // Subdivide relative motion to avoid missing a fast slash between rendered frames.
        float travel=Quaternion.Angle(rotation0,rotation1)*Mathf.Deg2Rad*BladeEnd+
                     Vector3.Distance(ball0,ball1)+Vector3.Distance(pivot0,pivot1);
        int steps=Mathf.Clamp(Mathf.CeilToInt(travel/.035f),1,512);
        for(int i=0;i<=steps;i++) {
            float t=(float)i/steps;
            Vector3 pivot=Vector3.Lerp(pivot0,pivot1,t), direction=Quaternion.Slerp(rotation0,rotation1,t)*Vector3.up;
            if(PointSegmentDistance(Vector3.Lerp(ball0,ball1,t),pivot+direction*BladeStart,pivot+direction*BladeEnd)<=radius)return true;
        }
        return false;
    }
    static float SampleRange(Vector2 range) => Random.Range(Mathf.Max(.1f,Mathf.Min(range.x,range.y)),Mathf.Max(.1f,Mathf.Max(range.x,range.y)));
    public static bool CanScore(float timeError,float window,float forwardAge) =>
        Mathf.Abs(timeError)<=window && forwardAge>=0 && forwardAge<=SwingGrace;
    public static float PointSegmentDistance(Vector3 point,Vector3 a,Vector3 b)
    {
        Vector3 ab=b-a;float t=ab.sqrMagnitude>0?Mathf.Clamp01(Vector3.Dot(point-a,ab)/ab.sqrMagnitude):0;
        return Vector3.Distance(point,a+ab*t);
    }
    void RemoveOrb(int index)
    {
        Destroy(orbs[index].body.gameObject);Destroy(orbs[index].marker.gameObject);orbs.RemoveAt(index);
    }
    void Split(Vector3 point)
    {
        for(int i=0;i<10;i++) {
            bool half=i<2;
            var part=Sphere(half?"Split orb piece":"Spark",point,half?orbRadius:.045f,half?ballMaterial:fragmentMaterial);
            if(half)part.localScale=new Vector3(orbRadius*.85f,orbRadius*1.8f,orbRadius*1.8f);
            var velocity=half?new Vector3(i==0?-1.6f:1.6f,.5f,0):Random.onUnitSphere*Random.Range(1f,2.5f);
            fragments.Add(new Fragment {body=part,velocity=velocity,remaining=.65f,lifetime=.65f,scale=part.localScale});
        }
    }
    void UpdateFragments(float dt)
    {
        for(int i=fragments.Count-1;i>=0;i--) {
            var part=fragments[i];part.remaining-=dt;
            if(part.remaining<=0){Destroy(part.body.gameObject);fragments.RemoveAt(i);continue;}
            part.velocity+=Vector3.down*dt;part.body.position+=part.velocity*dt;
            part.body.Rotate(0,0,150*dt);part.body.localScale=part.scale*(part.remaining/part.lifetime);
        }
    }
    void OnGUI()
    {
        if(receiver==null)return;
        WandUi.Ensure();
        var matrix=GUI.matrix;float scale=receiver.UiScale;
        GUI.matrix=Matrix4x4.Scale(Vector3.one*scale);
        float x=receiver.PanelWidth/scale,w=Screen.width/scale-x,height=Screen.height/scale;
        // The cropped game camera does not clear these margins each frame.
        var color=GUI.color;GUI.color=new Color(.055f,.08f,.12f);
        GUI.DrawTexture(new Rect(x,0,w,180),Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(x,height-110,w,110),Texture2D.whiteTexture);
        GUI.color=color;
        GUI.Label(new Rect(x,12,w,45),$"得分  {Score}",WandUi.Score);
        bool ringActive=sequence.Current==RingSequence.Phase.Ring;
        GUI.Label(new Rect(x,58,w,28),ringActive?$"圆环挑战    {Mathf.Max(0,RingSequence.WindowSeconds-sequence.Elapsed):F1} 秒":$"命中 {Hits}    漏球 {Misses}    圆环 {ringsPassed}",WandUi.Center);
        string status=paused?"已暂停":!receiver.IsTracking?"等待手机动作连接":ringActive?
            $"挑战进度  {Mathf.Min(circle.Degrees/CircleProgress.RequiredDegrees,1)*100:F0}%":
            sequence.Current==RingSequence.Phase.Clearing?"圆环即将出现":"光球靠近时，挥动魔杖";
        GUI.Label(new Rect(x,92,w,30),status,WandUi.Center);
        if(ringActive) {
            float barWidth=Mathf.Min(360,w-60);
            WandUi.Progress(new Rect(x+(w-barWidth)/2,130,barWidth,5),circle.Degrees/CircleProgress.RequiredDegrees);
        }
        if(clock<messageUntil)GUI.Label(new Rect(x,142,w,34),message,WandUi.Result);
        float cell=(w-40)/3;
        GUI.enabled=sequence.Current==RingSequence.Phase.Orbs;
        if(GUI.Button(new Rect(x+12,height-104,cell,44),"圆环挑战",WandUi.Button)) sequence.RequestRing();
        GUI.enabled=true;
        if(GUI.Button(new Rect(x+20+cell,height-104,cell,44),paused?"继续游戏":"暂停",WandUi.Primary))paused=!paused;
        if(GUI.Button(new Rect(x+28+cell*2,height-104,cell,44),"重置本轮",WandUi.Button))ResetRound();
        GUI.Label(new Rect(x+12,height-54,w-24,42),paused?"准备好后，点击继续游戏":"轻握手机 · 留出活动空间",WandUi.Center);
        GUI.matrix=matrix;
    }
    void OnDestroy()
    {
        if(visualRoot)Destroy(visualRoot.gameObject);
        foreach(var material in materials)if(material)Destroy(material);
    }
}
