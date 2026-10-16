using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class PhoneGyroDemo : MonoBehaviour
{
    public Transform stick;
    public bool directTracking = true;
    public bool swordPivot = true;
    [Range(0, 40)] public float smoothing = 25;
    public bool swingMovement = true;
    public WandMotion motion = new WandMotion();
    public Vector3 RestPosition { get; private set; }
    public bool IsSwinging => IsTracking && motion.IsSwinging;
    bool accelerationAvailable;
    Vector3 latestAcceleration;
    int posePort=5056, ackPort=5057;
    UdpClient udp;
    Thread reader;
    volatile bool running;
    readonly object gate = new object();
    string latest, error = "", session = "";
    int lastSequence = -1, lastCalibration = -1, packets;
    Quaternion origin = Quaternion.identity, raw = Quaternion.identity;
    bool calibrated;
    float lastReceived = -100, rateTime;
    int rateCount;
    float hz;
    Texture2D qr;
    Info info;
    GUIStyle title, body;
    Vector2 panelScroll;
    public bool IsTracking => calibrated && Time.realtimeSinceStartup-lastReceived<.5f;
    public int CalibrationVersion { get; private set; }

    [Serializable] public class Pose { public string session; public int seq; public float alpha, beta, gamma; public int calibration; public bool motion; public float ax, ay, az; }
    [Serializable] public class Info { public string url; public string status; }
    [Serializable] class Ack { public int seq; public float x,y,z,w,px,py,pz; public bool swinging; public string session; }

    // W3C intrinsic Z-X'-Y'' rotation; reflect Z to convert RH device frame
    // (X right, Y phone top, Z out of display) into Unity coordinates.
    public static Quaternion ToUnity(float alpha, float beta, float gamma) =>
        Quaternion.AngleAxis(alpha, Vector3.forward) *
        Quaternion.AngleAxis(-beta, Vector3.right) *
        Quaternion.AngleAxis(-gamma, Vector3.up);

    void Awake()
    {
        // Optional isolated loopback ports for automated player tests; normal startup is unchanged.
        posePort=PortArgument("-posePort",5056);ackPort=PortArgument("-ackPort",5057);
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        if (!stick) stick = MakeWorld();
        if (swordPivot) ConfigureSword(stick);
        RestPosition = stick.position;
        if(!GetComponent<SwordOrbGame>())gameObject.AddComponent<SwordOrbGame>();
        try {
            udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, posePort));
            running = true;
            reader = new Thread(ReadLoop) { IsBackground = true, Name = "Phone pose receiver" };
            reader.Start();
        } catch(Exception e) { error = $"Port {posePort} unavailable: " + e.Message; }
        StartCoroutine(Pairing());
        StartCoroutine(CapturePreview());
    }
    static int PortArgument(string name,int fallback)
    {
        var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,name);
        return index>=0 && index+1<args.Length && int.TryParse(args[index+1],out int port) && port>1024 && port<=65535 ? port : fallback;
    }
    void ReadLoop()
    {
        while(running) {
            try {
                IPEndPoint endpoint = null;
                var bytes = udp.Receive(ref endpoint);
                if(bytes.Length > 2048) continue;
                lock(gate) latest = Encoding.UTF8.GetString(bytes);
            } catch(SocketException) { if(!running) break; }
              catch(ObjectDisposedException) { break; }
        }
    }
    void Update()
    {
        string json;
        lock(gate) { json = latest; latest = null; }
        if(json != null) {
            try {
                var p = JsonUtility.FromJson<Pose>(json);
                if(p != null && !string.IsNullOrEmpty(p.session) &&
                   float.IsFinite(p.alpha) && float.IsFinite(p.beta) && float.IsFinite(p.gamma)) {
                    if(p.session != session) { session = p.session; lastSequence = -1; lastCalibration = -1; calibrated = false; }
                    if(p.seq > lastSequence) {
                        float sampleDt = Time.realtimeSinceStartup - lastReceived;
                        if (sampleDt >= .25f) motion.Reset();
                        lastSequence = p.seq;
                        raw = ToUnity(p.alpha,p.beta,p.gamma);
                        if(!calibrated || p.calibration != lastCalibration) { Calibrate();lastCalibration=p.calibration; }
                        accelerationAvailable = p.motion && float.IsFinite(p.ax) && float.IsFinite(p.ay) && float.IsFinite(p.az);
                        latestAcceleration=accelerationAvailable?WandMotion.ToGameAcceleration(Quaternion.Inverse(origin)*raw,new Vector3(p.ax,p.ay,p.az)):Vector3.zero;
                        motion.Sample(Quaternion.Inverse(origin)*raw, new Vector3(p.ax,p.ay,p.az), accelerationAvailable, sampleDt);
                        lastReceived = Time.realtimeSinceStartup;
                        packets++; rateCount++;
                    }
                }
            } catch(Exception e) { error = "Invalid pose: " + e.Message; }
        }
        if(Time.realtimeSinceStartup - rateTime >= 1) {
            hz=rateCount/Mathf.Max(.01f,Time.realtimeSinceStartup-rateTime); rateCount=0; rateTime=Time.realtimeSinceStartup;
        }
        var offset = motion.Step(Time.unscaledDeltaTime, IsTracking);
        stick.position = RestPosition + (swingMovement ? offset : Vector3.zero);
        if(calibrated && Time.realtimeSinceStartup-lastReceived<2) {
            Quaternion target=Quaternion.Inverse(origin)*raw;
            stick.rotation=directTracking || smoothing<=0 ? target : Quaternion.Slerp(stick.rotation,target,1-Mathf.Exp(-smoothing*Time.unscaledDeltaTime));
            var actual=stick.rotation;
            var position=stick.position;
            var ack=new Ack {seq=lastSequence,session=session,x=actual.x,y=actual.y,z=actual.z,w=actual.w,
                px=position.x,py=position.y,pz=position.z,swinging=IsSwinging};
            var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(ack));
            try { udp.Send(bytes,bytes.Length,new IPEndPoint(IPAddress.Loopback,ackPort)); }
            catch(SocketException) { /* Relay may have stopped; next pose will reconnect. */ }
        }
    }
    public void Calibrate() {
        origin=raw; calibrated=true; CalibrationVersion++; motion.Reset();
        if(stick) { stick.rotation=Quaternion.identity; stick.position=RestPosition; }
    }
    IEnumerator Pairing()
    {
        while(true) {
            var request=DownloadLocal("info");
            while(!request.IsCompleted)yield return null;
                if(!request.IsFaulted && !request.IsCanceled) {
                    var next=JsonUtility.FromJson<Info>(Encoding.UTF8.GetString(request.Result));
                    bool changed=info==null || info.url!=next.url || !qr; info=next;
                    if(changed) {
                        var image=DownloadLocal("qr.png");
                        while(!image.IsCompleted)yield return null;
                        if(!image.IsFaulted && !image.IsCanceled) { if(qr)Destroy(qr);qr=new Texture2D(2,2);qr.LoadImage(image.Result); }
                    }
                }
            yield return new WaitForSecondsRealtime(3);
        }
    }
    static Task<byte[]> DownloadLocal(string route) => Task.Run(()=> {
        // Loopback pairing must not travel through the machine's system proxy.
        var request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:8765/"+route);
        request.Proxy=null;request.Timeout=3000;request.ReadWriteTimeout=3000;
        using(var response=request.GetResponse())
        using(var input=response.GetResponseStream())
        using(var buffer=new System.IO.MemoryStream()) { input.CopyTo(buffer);return buffer.ToArray(); }
    });
    void OnGUI()
    {
        if(title==null) { title=new GUIStyle(GUI.skin.label){fontSize=26,wordWrap=true};body=new GUIStyle(GUI.skin.label){fontSize=16,wordWrap=true}; }
        GUI.Box(new Rect(16,16,350,Screen.height-32),GUIContent.none);
        GUILayout.BeginArea(new Rect(32,30,318,Screen.height-55));
        panelScroll=GUILayout.BeginScrollView(panelScroll);
        GUILayout.Label("PHONE → UNITY",title);
        GUILayout.Label("Live rotation + virtual wand swing",body);
        GUILayout.Space(10);
        bool live=Time.realtimeSinceStartup-lastReceived<2;
        GUILayout.Label(live ? $"CONNECTED  |  {hz:F0} samples/s" : "WAITING / phone paused",body);
        GUILayout.Label("1. Scan with iPhone camera\n2. Open in Safari, allow motion\n3. Hold upright and tap Calibrate",body);
        if(qr) GUILayout.Label(qr,GUILayout.Width(240),GUILayout.Height(240));
        else GUILayout.Label("Start Tools/start.ps1 to create the phone link.",body);
        if(info!=null) {
            GUILayout.Label(info.status ?? "",body);
            if(GUILayout.Button("Open QR / pairing page",GUILayout.Height(32))) Application.OpenURL("http://127.0.0.1:8765/pair");
        }
        GUI.enabled=live;
        if(GUILayout.Button("Calibrate current pose",GUILayout.Height(36)))Calibrate();
        GUI.enabled=true;
        directTracking=GUILayout.Toggle(directTracking,"Direct tracking (lowest local delay)");
        GUILayout.Label($"Smoothing speed: {smoothing:F0} (0 = direct)",body);
        smoothing=GUILayout.HorizontalSlider(smoothing,0,40);
        swingMovement=GUILayout.Toggle(swingMovement,"Move handle with swings / auto return");
        GUILayout.Label($"Swing strength: {motion.sensitivity:F1}",body);
        motion.sensitivity=GUILayout.HorizontalSlider(motion.sensitivity,0,2);
        GUILayout.Label($"Vertical response: {motion.axisGain.y:F1}",body);
        motion.axisGain.y=GUILayout.HorizontalSlider(motion.axisGain.y,1,4);
        GUILayout.Label($"Movement input X/Y/Z: {latestAcceleration.x:F2} / {latestAcceleration.y:F2} / {latestAcceleration.z:F2}",body);
        GUILayout.Label("Blue = phone front\nGold = phone top\nRed = phone right side",body);
        GUILayout.Label($"Packets: {packets}\n{(accelerationAvailable && live ? "Motion sensor + rotation" : "Rotation swing fallback")}\nVirtual movement; not real-world distance.",body);
        if(error.Length>0)GUILayout.Label(error,body);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
    void OnDestroy()
    {
        running=false;udp?.Close();reader?.Join(500);
        if(qr)Destroy(qr);
    }
    IEnumerator CapturePreview()
    {
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"-previewPath");
        if(index<0||index+1>=args.Length)yield break;
        yield return new WaitForSecondsRealtime(5);
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(args[index+1]);
    }
    public static Transform MakeWorld()
    {
        var cameraObject=new GameObject("Main Camera");cameraObject.tag="MainCamera";
        var camera=cameraObject.AddComponent<Camera>();cameraObject.AddComponent<AudioListener>();
        camera.transform.position=new Vector3(4,2.2f,-7);camera.transform.LookAt(Vector3.zero);
        camera.rect=new Rect(.3f,0,.7f,1);camera.backgroundColor=new Color(.055f,.08f,.12f);camera.clearFlags=CameraClearFlags.SolidColor;
        camera.fieldOfView=40;
        var light=new GameObject("Key Light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(35,-30,0);
        RenderSettings.ambientLight=new Color(.45f,.48f,.55f);
        var root=new GameObject("Phone Stick (rotates around centre)").transform;
        Cube("Stick",root,Vector3.zero,new Vector3(.24f,3,.24f),new Color(.2f,.7f,.68f));
        Cube("Phone front",root,new Vector3(0,0,-.13f),new Vector3(.2f,2.6f,.03f),new Color(.1f,.4f,1));
        Cube("Top marker",root,new Vector3(0,1.45f,0),new Vector3(.4f,.25f,.4f),new Color(1,.65f,.1f));
        Cube("Right marker",root,new Vector3(.2f,.8f,0),new Vector3(.2f,.18f,.2f),Color.red);
        Cube("Floor",null,new Vector3(0,-2,0),new Vector3(5,.08f,5),new Color(.13f,.17f,.23f));
        return root;
    }
    // Move the geometry relative to its root, leaving the lower end at the pivot.
    // Applied at runtime so existing saved camera/scene edits remain intact.
    public static void ConfigureSword(Transform root)
    {
        root.name="Sword (pivot at handle base)";
        root.position=new Vector3(0,-1.5f,0);
        SetPart(root,"Stick",new Vector3(0,1.85f,0),new Vector3(.18f,2.7f,.18f));
        SetPart(root,"Phone front",new Vector3(0,1.85f,-.105f),new Vector3(.14f,2.6f,.03f));
        SetPart(root,"Top marker",new Vector3(0,3.23f,0),new Vector3(.18f,.12f,.18f));
        SetPart(root,"Right marker",new Vector3(.14f,.65f,0),new Vector3(.12f,.12f,.18f));
        if(!root.Find("Handle"))Cube("Handle",root,new Vector3(0,.25f,0),new Vector3(.23f,.5f,.23f),new Color(.15f,.17f,.2f));
        if(!root.Find("Guard"))Cube("Guard",root,new Vector3(0,.5f,0),new Vector3(.65f,.10f,.28f),new Color(.7f,.7f,.75f));
    }
    static void SetPart(Transform root,string name,Vector3 position,Vector3 scale)
    {
        var part=root.Find(name);
        if(part) { part.localPosition=position;part.localScale=scale; }
    }
    static void Cube(string name,Transform parent,Vector3 position,Vector3 scale,Color color)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);
        go.transform.localPosition=position;go.transform.localScale=scale;
        var mat=new Material(Shader.Find("Standard"));mat.color=color;go.GetComponent<Renderer>().sharedMaterial=mat;
    }
}
