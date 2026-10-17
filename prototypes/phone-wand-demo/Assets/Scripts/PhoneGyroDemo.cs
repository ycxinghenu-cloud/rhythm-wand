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
    public int PoseVersion { get; private set; }
    public float PoseInterval { get; private set; }
    public float UiScale => Mathf.Clamp(Screen.height / 900f, .8f, 1.6f);
    public float PanelWidth => Mathf.Min(360 * UiScale, Screen.width * .36f);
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
    bool advancedSettings, showPairing;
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
                        PoseVersion++; PoseInterval=sampleDt;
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
        // Preserve the original bounded X/Y/Z hand movement in BOTH encounters.
        stick.position = RestPosition + (swingMovement ? offset : Vector3.zero);
        if(calibrated && Time.realtimeSinceStartup-lastReceived<2) {
            // Encounters only observe this pose; all play uses the same physical mapping.
            Quaternion target=Quaternion.Inverse(origin)*raw;
            stick.rotation=directTracking || smoothing<=0 ? target :
                Quaternion.Slerp(stick.rotation,target,1-Mathf.Exp(-smoothing*Time.unscaledDeltaTime));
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
        WandUi.Ensure();
        var matrix=GUI.matrix;
        GUI.matrix=Matrix4x4.Scale(Vector3.one*UiScale);
        float width=PanelWidth/UiScale,height=Screen.height/UiScale;
        WandUi.Fill(new Rect(0,0,width,height),new Color(.035f,.055f,.085f));
        WandUi.Fill(new Rect(width-1,20,1,height-40),new Color(.14f,.22f,.28f));
        GUILayout.BeginArea(new Rect(24,24,width-48,height-48));
        panelScroll=GUILayout.BeginScrollView(panelScroll);
        GUILayout.Label("手机体感游戏",WandUi.Caption);
        GUILayout.Label("律动魔杖",WandUi.Title);
        GUILayout.Label("握住手机，让魔杖随你而动",WandUi.Small);
        GUILayout.Space(18);
        bool live=IsTracking;
        GUILayout.BeginVertical(WandUi.Card);
        var statusStyle=new GUIStyle(WandUi.Body);
        statusStyle.normal.textColor=live?WandUi.Accent:WandUi.Warm;
        GUILayout.Label(live?"● 手机已连接":packets>0?"● 动作已中断":"● 等待手机连接",statusStyle);
        GUILayout.Label(live?"保持手机控制页在前台":packets>0?"回到手机控制页，重新启用连接":"完成下方步骤即可开始",WandUi.Small);
        GUILayout.EndVertical();
        GUILayout.Space(10);
        if(live) {
            GUILayout.Label("转动手机控制朝向，轻挥手机移动魔杖。",WandUi.Body);
            GUILayout.Space(8);
        }
        if(live && GUILayout.Button(showPairing?"收起连接二维码":"查看连接二维码",WandUi.Button,GUILayout.Height(40)))showPairing=!showPairing;
        if(!live || showPairing) {
            GUILayout.Label("扫码 → 启用传感器 → 校准",WandUi.Body);
            GUILayout.Label("电脑连接手机热点后，扫码打开控制页。",WandUi.Small);
            GUILayout.Space(10);
            if(qr) {
                float size=Mathf.Min(238,width-68);
                GUILayout.BeginHorizontal();GUILayout.FlexibleSpace();
                GUILayout.Label(qr,GUILayout.Width(size),GUILayout.Height(size));
                GUILayout.FlexibleSpace();GUILayout.EndHorizontal();
            } else GUILayout.Label("请先运行“启动手机连接”，等待二维码生成。",WandUi.Small);
            if(GUILayout.Button("打开配对页面",WandUi.Button,GUILayout.Height(40)))Application.OpenURL("http://127.0.0.1:8765/pair");
            GUILayout.Space(8);
        }
        GUI.enabled=live;
        if(GUILayout.Button("重新校准",WandUi.Primary,GUILayout.Height(46)))Calibrate();
        GUI.enabled=true;
        GUILayout.Label("握持舒适姿态，校准后开始挥动",WandUi.Small);
        if(GUILayout.Button(Screen.fullScreen?"切换为窗口":"切换为全屏",WandUi.Button,GUILayout.Height(40)))Screen.fullScreen=!Screen.fullScreen;
        GUILayout.Space(12);
        if(GUILayout.Button(advancedSettings?"− 收起高级设置":"+ 高级设置",WandUi.Button,GUILayout.Height(40)))advancedSettings=!advancedSettings;
        if(advancedSettings) {
            GUILayout.BeginVertical(WandUi.Card);
            directTracking=GUILayout.Toggle(directTracking,"直接跟随",WandUi.Toggle);
            GUI.enabled=!directTracking;
            GUILayout.Label($"平滑速度  {smoothing:F0}",WandUi.Small);
            smoothing=GUILayout.HorizontalSlider(smoothing,0,40);
            GUI.enabled=true;
            swingMovement=GUILayout.Toggle(swingMovement,"挥动位移与自动回位",WandUi.Toggle);
            GUILayout.Label($"位移强度  {motion.sensitivity:F1}",WandUi.Small);
            motion.sensitivity=GUILayout.HorizontalSlider(motion.sensitivity,0,2);
            GUILayout.Label($"上下响应  {motion.axisGain.y:F1}",WandUi.Small);
            motion.axisGain.y=GUILayout.HorizontalSlider(motion.axisGain.y,1,4);
            GUILayout.Space(10);
            GUILayout.Label($"接收速率  {hz:F0} 次/秒\n累计数据包  {packets}",WandUi.Small);
            GUILayout.Label($"加速度 X / Y / Z\n{latestAcceleration.x:F2} / {latestAcceleration.y:F2} / {latestAcceleration.z:F2}",WandUi.Small);
            GUILayout.Label(accelerationAvailable&&live?"输入：动作传感器与朝向":"输入：仅朝向或等待数据",WandUi.Small);
            if(info!=null)GUILayout.Label("服务诊断："+(info.status??""),WandUi.Small);
            if(error.Length>0)GUILayout.Label(error,WandUi.Small);
            GUILayout.EndVertical();
        }
        if(error.Length>0 && !advancedSettings)GUILayout.Label("接收异常，请展开高级设置查看详情",WandUi.Small);
        GUILayout.Space(14);
        GUILayout.Label("握稳手机，留出挥动空间",WandUi.Small);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.matrix=matrix;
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
        root.position=new Vector3(0,-2.75f,0);
        SetPart(root,"Stick",new Vector3(0,1.85f,0),new Vector3(.18f,2.7f,.18f));
        SetPart(root,"Phone front",new Vector3(0,1.85f,-.105f),new Vector3(.14f,2.6f,.03f));
        SetPart(root,"Top marker",new Vector3(0,3.23f,0),new Vector3(.18f,.12f,.18f));
        SetPart(root,"Right marker",new Vector3(.14f,.65f,0),new Vector3(.12f,.12f,.18f));
        if(!root.Find("Handle"))Cube("Handle",root,new Vector3(0,.25f,0),new Vector3(.23f,.5f,.23f),new Color(.15f,.17f,.2f));
        if(!root.Find("Guard"))Cube("Guard",root,new Vector3(0,.5f,0),new Vector3(.65f,.10f,.28f),new Color(.7f,.7f,.75f));
        WandAppearance.Apply(root);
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
