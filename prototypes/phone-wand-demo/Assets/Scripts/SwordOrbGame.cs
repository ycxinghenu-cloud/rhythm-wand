using System.Collections.Generic;
using UnityEngine;

// Beginner practice: phone orientation plus a bounded, moving virtual handle.
// LateUpdate runs after PhoneGyroDemo has applied the latest phone pose.
public class SwordOrbGame : MonoBehaviour
{
    public Vector2 orbSpeedRange=new Vector2(2.4f,2.8f);
    public Vector2 spawnIntervalRange=new Vector2(1.75f,2.5f);
    [Min(1)] public float approachDistance=3.9f;
    [Range(.2f,2)] public float hitWindow=1.4f;
    [Range(.1f,.6f)] public float orbRadius=.30f;
    [Min(0)] public float minimumForwardSpeed=.06f;
    public int Score { get; private set; }
    public int Hits { get; private set; }
    public int Misses { get; private set; }
    const float BladeStart=.5f, BladeEnd=3.2f, BladeRadius=.14f;
    const float SwingGrace=.35f;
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
    string message="";
    GUIStyle scoreStyle, hintStyle;
    class Orb { public Transform body, marker; public Vector3 target; public float arrival, speed; }
    class Fragment { public Transform body; public Vector3 velocity; public float remaining, lifetime; public Vector3 scale; }

    void Start()
    {
        receiver=GetComponent<PhoneGyroDemo>();sword=receiver.stick;
        visualRoot=new GameObject("Orb practice visuals").transform;
        ballMaterial=Material(new Color(.25f,1,.95f));
        guideMaterial=Material(new Color(.12f,.38f,.48f));
        fragmentMaterial=Material(new Color(1,.85f,.3f));
        // Frame the complete circle including the lower half; floor must not hide it.
        if(Camera.main) { Camera.main.transform.position=receiver.RestPosition+new Vector3(0,0,-12.5f);Camera.main.transform.rotation=Quaternion.identity;Camera.main.fieldOfView=48; }
        var floor=GameObject.Find("Floor");if(floor)floor.transform.position=new Vector3(0,receiver.RestPosition.y-4.1f,0);
        var arc=new GameObject("Reachable full circle").AddComponent<LineRenderer>();
        arc.transform.SetParent(visualRoot);arc.sharedMaterial=guideMaterial;arc.widthMultiplier=.018f;
        arc.positionCount=65;
        for(int i=0;i<65;i++)arc.SetPosition(i,receiver.RestPosition+TargetOffset(i*360f/64f,2.75f));
        ResetRound();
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
        // The target lies on a radius reachable by the outer third (2.3..3.2) of the blade.
        const float forward=.25f;
        float planar=Mathf.Sqrt(radius*radius-forward*forward), angle=degrees*Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle)*planar,Mathf.Sin(angle)*planar,forward);
    }
    void SpawnOrb()
    {
        // First target is overhead for onboarding, then use the entire 360-degree circle.
        float angle=spawnIndex++==0 ? 90 : Random.Range(0f,360f);
        var target=receiver.RestPosition+TargetOffset(angle,Random.Range(2.55f,2.95f));
        float speed=SampleRange(orbSpeedRange);
        var orb=new Orb { target=target,arrival=clock+approachDistance/speed,speed=speed };
        orb.body=Sphere("Incoming light orb",target+Vector3.forward*approachDistance,orbRadius,ballMaterial);
        orb.marker=Sphere("Aim here",target,.07f,guideMaterial);
        orbs.Add(orb);
    }
    public void ResetRound()
    {
        foreach(var orb in orbs){Destroy(orb.body.gameObject);Destroy(orb.marker.gameObject);}orbs.Clear();
        foreach(var part in fragments)Destroy(part.body.gameObject);fragments.Clear();
        Score=Hits=Misses=spawnIndex=0;clock=0;nextSpawn=SampleRange(spawnIntervalRange);lastForward=-100;
        wasActive=false;message="";paused=false;SpawnOrb();
    }
    void LateUpdate()
    {
        if(!sword)return;
        bool active=receiver.IsTracking&&!paused;
        if(!active || !wasActive || calibration!=receiver.CalibrationVersion) {
            previousRotation=sword.rotation;previousPivot=sword.position;lastForward=-100;
            calibration=receiver.CalibrationVersion;wasActive=active;
            return; // Reconnection/calibration must not manufacture a slash.
        }
        float dt=Time.deltaTime;if(dt<=0)return;
        clock+=dt;
        Vector3 oldTip=previousPivot+previousRotation*Vector3.up*BladeEnd;
        Vector3 newTip=sword.position+sword.rotation*Vector3.up*BladeEnd;
        // A real input gesture is required: spring return alone must never award points.
        // Accept lateral and vertical slashes as well as forward thrusts.
        if(receiver.IsSwinging && Vector3.Distance(newTip,oldTip)/dt>=minimumForwardSpeed)lastForward=clock;
        if(clock>=nextSpawn){SpawnOrb();nextSpawn=clock+SampleRange(spawnIntervalRange);}
        for(int i=orbs.Count-1;i>=0;i--) {
            var orb=orbs[i];Vector3 oldBall=orb.body.position;
            Vector3 newBall=orb.target+Vector3.forward*(orb.arrival-clock)*orb.speed;
            orb.body.position=newBall;
            float timeError=clock-orb.arrival;
            if(CanScore(timeError,hitWindow,clock-lastForward) &&
               SweptContact(previousPivot,sword.position,previousRotation,sword.rotation,oldBall,newBall,orbRadius+BladeRadius)) {
                Score+=100;Hits++;message="SLASH!  +100";messageUntil=clock+1;
                Debug.Log($"ORB_HIT score={Score} hits={Hits}");
                Split(orb.body.position);RemoveOrb(i);
            } else if(timeError>hitWindow) {
                Misses++;message="MISS - try the next one";messageUntil=clock+1;RemoveOrb(i);
                Debug.Log($"ORB_MISS score={Score} misses={Misses}");
            }
        }
        UpdateFragments(dt);
        previousRotation=sword.rotation;previousPivot=sword.position;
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
        if(scoreStyle==null) {
            scoreStyle=new GUIStyle(GUI.skin.label){fontSize=32,alignment=TextAnchor.MiddleCenter};
            hintStyle=new GUIStyle(GUI.skin.label){fontSize=17,alignment=TextAnchor.MiddleCenter,wordWrap=true};
        }
        float x=Screen.width*.3f,w=Screen.width*.7f;
        GUI.Label(new Rect(x,12,w,45),$"SCORE  {Score}",scoreStyle);
        GUI.Label(new Rect(x,56,w,26),$"HITS {Hits}     MISSES {Misses}     +100 / orb",hintStyle);
        string status=paused?"PAUSED":receiver!=null&&!receiver.IsTracking?"Connect phone to start / resume":"Aim at the dot. Swing or push as the orb arrives; the handle returns automatically.";
        GUI.Label(new Rect(x,86,w,46),status,hintStyle);
        if(clock<messageUntil)GUI.Label(new Rect(x,140,w,34),message,scoreStyle);
        if(GUI.Button(new Rect(x+w/2-115,Screen.height-48,110,32),paused?"Resume":"Pause"))paused=!paused;
        if(GUI.Button(new Rect(x+w/2+5,Screen.height-48,110,32),"Reset score"))ResetRound();
    }
    void OnDestroy()
    {
        if(visualRoot)Destroy(visualRoot.gameObject);
        foreach(var material in materials)if(material)Destroy(material);
    }
}
