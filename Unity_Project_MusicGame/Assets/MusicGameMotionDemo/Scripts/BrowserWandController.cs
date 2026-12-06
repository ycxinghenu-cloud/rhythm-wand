using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>
    /// Drives the PC wand from browser IMU data. Offsets are bounded game motion,
    /// not measured physical positions. A bounded grip assist improves screen reach
    /// without changing the calibrated rotation or extending the judgement tip.
    /// </summary>
    public sealed class BrowserWandController : MonoBehaviour, IMotionGestureSource
    {
        [SerializeField] private UdpReceiver receiver;
        [SerializeField] private string playerId = "P1";
        [SerializeField, Min(0.01f)] private float positionScale = 1f;
        [SerializeField, Min(0.1f)] private float positionRadius = 4.35f;
        [SerializeField, Min(0.1f)] private float wandLength = 0.64f;
        [SerializeField, Min(0.01f)] private float wandRadius = 0.045f;
        // Slightly below the midpoint from guide centre to bottom; camera stays fixed.
        [SerializeField] private Vector3 neutralGripPosition = new Vector3(0f, -0.43f, 1.55f);
        [SerializeField] private Vector2 tiltReach = new Vector2(0.15f, 0.25f);
        [SerializeField, Min(0f)] private float positionSmoothing = 18f;
        [SerializeField, Min(0f)] private float rotationSmoothing = 20f;

        private readonly BrowserPoseMapper browser = new BrowserPoseMapper();
        private readonly StableBrowserRotation stableRotation = new StableBrowserRotation();
        private bool naturalRotation=true, jitterSmoothing;
        private string inputStream;
        public bool BrowserHasAcceleration => browser.HasAcceleration;
        private CarvedWandVisual wandVisual;
        private GameObject wandModelInstance;
        private Transform modelMirrorRoot;
        private Material trailMaterial;
        private Transform wandTip;
        private TrailRenderer trail;
        private Vector3 neutralPosition;
        private Vector3 virtualVelocity;
        private Vector3 lastPosition;
        private long lastSequence = -1;
        private long latestMotionSequence = -1;
        private MotionPacket latestCastPacket;
        private float lastUpdateDelta = 1f / 60f;
        private float visualSpeed;
        private bool hasPose;
        private int lastCalibrationId = -1;
        private double lastSampleTime = -1d;
        private Camera viewCamera;
        private bool screenAimEnabled, hasScreenPose;
        private bool screenAimTargetFrozen;
        private Vector2 screenAimAnchor = CalibratedScreenAim.Center;
        private Vector2 screenPoint = CalibratedScreenAim.Center, screenGoal = CalibratedScreenAim.Center;
        private Quaternion screenRotation = Quaternion.identity, screenRotationGoal = Quaternion.identity;
        private ScreenAimProfile screenProfile = new ScreenAimProfile();
        private string AimPreference => "RhythmWand.PveNotes.ScreenAim.v1."+playerId+".";
        public bool ScreenAimEnabled => screenAimEnabled;
        public Vector2 ScreenAimAnchor => screenAimAnchor;
        public ScreenAimProfile AimProfile => screenProfile;
        public Quaternion CalibratedRotation => screenAimEnabled?stableRotation.Rotation:browser.Rotation;
        public bool NaturalRotation => naturalRotation;
        public bool JitterSmoothing => jitterSmoothing;
        public string StabilityStatus => !jitterSmoothing?"抑抖已关闭；保持原朝向响应":!IsConnected?"等待手机连接":
            "轻微抑抖中（不自动纠正长期漂移）";

        public void InitializeScreenAim()
        {
            try {
                var saved=JsonUtility.FromJson<ScreenAimProfile>(PlayerPrefs.GetString(AimPreference+"Profile",""));
                if(saved!=null && saved.IsValid) screenProfile=saved;
            } catch(System.ArgumentException) { }
            screenAimEnabled=PlayerPrefs.GetInt(AimPreference+"Enabled",1)==1;
            naturalRotation=PlayerPrefs.GetInt(AimPreference+"NaturalRotation",1)==1;
            // Do not inherit the failed gyro experiment's ON flag.
            jitterSmoothing=PlayerPrefs.GetInt(AimPreference+"BoundedSmoothing.v2",1)==1;
        }
        public void SetNaturalRotation(bool value)
        {naturalRotation=value;PlayerPrefs.SetInt(AimPreference+"NaturalRotation",value?1:0);}
        public void SetJitterSmoothing(bool value)
        {jitterSmoothing=value;PlayerPrefs.SetInt(AimPreference+"BoundedSmoothing.v2",value?1:0);}
        public void SetScreenAimEnabled(bool value)
        {
            screenAimEnabled=value;PlayerPrefs.SetInt(AimPreference+"Enabled",value?1:0);
            ResetVisualPose();
        }
        public void SetScreenAimAnchor(Vector2 anchor)
        {
            if(float.IsNaN(anchor.x)||float.IsInfinity(anchor.x)||float.IsNaN(anchor.y)||float.IsInfinity(anchor.y))
                throw new System.ArgumentException("Screen aim anchor must be finite.",nameof(anchor));
            screenAimAnchor=new Vector2(Mathf.Clamp(anchor.x,.1f,.9f),Mathf.Clamp(anchor.y,.1f,.9f));
            screenPoint=screenGoal=screenAimAnchor;
            hasScreenPose=false;
            if(screenAimEnabled&&viewCamera!=null&&wandTip!=null)
            {
                var displayedRotation=naturalRotation?stableRotation.Rotation:screenRotationGoal;
                PositionTipAtScreenPoint(screenAimAnchor,viewCamera.transform.rotation*displayedRotation);
            }
        }
        public void SetScreenAimTargetFrozen(bool frozen)
        {
            screenAimTargetFrozen=frozen;
            if(!frozen) {hasScreenPose=true;return;}
            screenPoint=screenGoal=screenAimAnchor;
            var displayedRotation=naturalRotation?stableRotation.Rotation:screenRotationGoal;
            screenRotation=screenRotationGoal=displayedRotation;
            hasScreenPose=true;
            if(screenAimEnabled&&viewCamera!=null&&wandTip!=null)
                PositionTipAtScreenPoint(screenAimAnchor,viewCamera.transform.rotation*displayedRotation);
        }
        public void SetModelMirrored(bool mirrored)
        {
            if(modelMirrorRoot!=null)
                modelMirrorRoot.localScale=new Vector3(mirrored?-1f:1f,1f,1f);
        }
        public void SetAimProfile(ScreenAimProfile value)
        {
            if(value==null || !value.IsValid) throw new System.ArgumentException("Invalid aim profile");
            screenProfile=JsonUtility.FromJson<ScreenAimProfile>(JsonUtility.ToJson(value));
            PlayerPrefs.SetString(AimPreference+"Profile",JsonUtility.ToJson(screenProfile));
            hasScreenPose=false;
        }
        public void SetAimSensitivity(float horizontal,float vertical)
        {
            screenProfile.horizontalSensitivity=Mathf.Clamp(horizontal,.5f,1.6f);
            screenProfile.verticalSensitivity=Mathf.Clamp(vertical,.5f,1.6f);
            PlayerPrefs.SetString(AimPreference+"Profile",JsonUtility.ToJson(screenProfile));
        }

        // Calibrated upright pose is shared with the browser mapper.
        public static Quaternion NeutralWandRotation => BrowserPoseMapper.NeutralWandRotation;

        public float Speed => visualSpeed;
        public bool IsConnected => TryGetFreshPacket(out _);
        public Vector3 CurrentDirection => transform.up;
        public Vector3 VirtualOriginPosition => transform.localPosition;
        public Vector3 VirtualDisplacement => transform.localPosition - neutralPosition;
        public Vector3 VirtualVelocity => virtualVelocity;
        public Vector3 LatestLinearAcceleration => Vector3.zero;
        public Vector2 LatestPlanarAcceleration => new Vector2(virtualVelocity.x, virtualVelocity.y);
        public long LatestMotionSequence => latestMotionSequence;
        public long LatestCastSequence => latestCastPacket == null ? -1 :
            (latestCastPacket.eventId != 0 ? latestCastPacket.eventId : latestCastPacket.clientTimestamp);

        public bool TryAdvanceCast()
        {
            if (receiver == null || !receiver.TryConsumeCast(playerId, out var packet)) return false;
            latestCastPacket = packet;
            return true;
        }

        public void DiscardPendingCasts()
        {
            // Also advance the sequence watermark so paused presses cannot replay.
            while (TryAdvanceCast()) { }
        }

        // AI辅助：队友将命中回执与当前席位的按键事件、输入流和校准编号匹配，避免旧按键得到确认。
        public void ConfirmCastHit(long eventId)
        {
            if (latestCastPacket == null || latestCastPacket.eventId != eventId || receiver == null) return;
            if (receiver.TryGetSample(playerId, out var sample) && sample.StreamId == latestCastPacket.streamId
                && sample.CalibrationId == latestCastPacket.calibrationId)
                receiver.SendCastHit(latestCastPacket);
        }
        public Vector3 WandTipWorldPosition => wandTip != null ? wandTip.position : transform.position;
        public bool HasLinearAcceleration => false;

        public bool TryGetLatestPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) &&
                   (packet = sample.Packet) != null;
        }

        public void Configure(UdpReceiver source, string id, Color color, int layer, Camera camera,
            GameObject modelPrefab = null, bool mirrorModelX = false)
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            receiver = source;
            playerId = id;
            viewCamera = camera;
            neutralPosition = neutralGripPosition;
            transform.localPosition = neutralPosition;
            transform.localRotation = NeutralWandRotation;
            CreateVisuals(color, layer, modelPrefab, mirrorModelX);
            if (receiver != null) receiver.CalibrationRequested += OnCalibrationRequested;
        }

        // Integration defaults to the main project's acceleration/spring movement,
        // without the prototype's additional pitch-driven grip displacement.
        public void UseMainProjectTranslation() { tiltReach=Vector2.zero; }

        private void Awake()
        {
            neutralPosition = neutralGripPosition;
        }

        private void OnDestroy()
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            if (trailMaterial != null)
            {
                if (Application.isPlaying) Destroy(trailMaterial);
                else DestroyImmediate(trailMaterial);
            }
        }

        private void Update()
        {
            lastUpdateDelta = Mathf.Clamp(Time.unscaledDeltaTime, 0.005f, 0.08f);
            PlayerMotionSample webSample=null;
            bool webFresh=receiver!=null && receiver.TryGetSample(playerId,out webSample) &&
                receiver.IsFresh(webSample) && webSample.Packet?.type=="browser-motion";
            if (webFresh)
            {
                var incoming=webSample.Packet;
                if (inputStream!=incoming.streamId) { inputStream=incoming.streamId; OnCalibrationRequested(playerId); }
                browser.Sample(incoming);
                stableRotation.Sample(incoming,jitterSmoothing);
                browser.Step(Time.unscaledDeltaTime,true);
            }
            else browser.Step(Time.unscaledDeltaTime,false);
            // Expose the first press. The rhythm game consumes any others in this frame
            // individually, so each judgement acknowledges the corresponding phone press.
            TryAdvanceCast();

            if (!TryGetFreshPacket(out var packet))
            {
                virtualVelocity = Vector3.zero;
                lastSequence = -1;
                lastSampleTime = -1d;
                visualSpeed = Mathf.Lerp(visualSpeed, 0f, 1f - Mathf.Exp(-8f * lastUpdateDelta));
                SetVisualState(false, false);
                return;
            }

            if (packet.calibrationId != lastCalibrationId)
            {
                lastCalibrationId = packet.calibrationId;
                lastSequence = -1;
                lastSampleTime = -1d;
                virtualVelocity = Vector3.zero;
                visualSpeed = 0f;
                hasScreenPose = false;
                trail?.Clear();
            }

            var targetRotation = (browser.Rotation * NeutralWandRotation).normalized;
            var targetPosition = neutralPosition + Vector3.ClampMagnitude(
                browser.Offset * positionScale + GripAssist(browser.Rotation, tiltReach), positionRadius);
            if (screenAimEnabled && viewCamera != null)
            {
                ApplyScreenAim(lastUpdateDelta);
                targetPosition=transform.localPosition;
                hasPose=true;
            }
            else if (!hasPose)
            {
                transform.localPosition = targetPosition;
                transform.localRotation = targetRotation;
                lastPosition = targetPosition;
                hasPose = true;
            }
            else
            {
                // Reduce fast-motion lag without extrapolation or integration.
                var response = Mathf.Lerp(positionSmoothing, Mathf.Max(positionSmoothing, 45f),
                    Mathf.Clamp01(Vector3.Distance(transform.localPosition, targetPosition) / 0.25f));
                var positionBlend = 1f - Mathf.Exp(-response * lastUpdateDelta);
                var rotationBlend = 1f - Mathf.Exp(-rotationSmoothing * lastUpdateDelta);
                transform.localPosition = Vector3.Lerp(transform.localPosition, targetPosition, positionBlend);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, targetRotation, rotationBlend);
            }

            var sampleTime = Time.unscaledTimeAsDouble;
            var sampleDelta = sampleTime - lastSampleTime;
            virtualVelocity = lastSequence >= 0 && lastSampleTime >= 0d && sampleDelta > 0d && sampleDelta < 0.5d
                ? (targetPosition - lastPosition) / Mathf.Max((float)sampleDelta, 0.005f)
                : Vector3.zero;
            visualSpeed = Mathf.Lerp(visualSpeed, Mathf.Min(virtualVelocity.magnitude, 12f),
                1f - Mathf.Exp(-10f * lastUpdateDelta));
            lastPosition = targetPosition;
            lastSequence = packet.seq;
            lastSampleTime = sampleTime;
            latestMotionSequence = packet.seq;
            TraceMotion(packet);

            SetVisualState(true, true);
        }

        private void ApplyScreenAim(float dt)
        {
            var aimRotation=stableRotation.Rotation;
            if(CalibratedScreenAim.TryEvaluate(aimRotation,screenProfile,out var point,out var rotation))
            {
                var normalizedOffset=new Vector2(
                    (point.x-CalibratedScreenAim.Center.x)/CalibratedScreenAim.Reach.x,
                    (point.y-CalibratedScreenAim.Center.y)/CalibratedScreenAim.Reach.y);
                screenGoal=screenAimTargetFrozen
                    ? screenAimAnchor
                    : CalibratedScreenAim.MapAroundAnchor(normalizedOffset,screenAimAnchor);
                if(!naturalRotation)screenRotationGoal=rotation;
            }
            // Natural wrist pose affects the mesh only. GripForTip compensates
            // the grip so the real visible/judged tip remains on screenPoint.
            if(naturalRotation)screenRotationGoal=aimRotation;
            if(!hasScreenPose) {screenPoint=screenGoal;screenRotation=screenRotationGoal;hasScreenPose=true;}
            else {
                float blend=1-Mathf.Exp(-20*dt);
                screenPoint=Vector2.Lerp(screenPoint,screenGoal,blend);
                screenRotation=Quaternion.Slerp(screenRotation,screenRotationGoal,blend);
            }
            var worldRotation=viewCamera.transform.rotation*screenRotation;
            PositionTipAtScreenPoint(screenPoint,worldRotation);
        }

        private void PositionTipAtScreenPoint(Vector2 point,Quaternion worldRotation)
        {
            // 按模型实际杖尖相对根节点的偏移反算握柄，使可见杖尖落在目标位置。
            var localTipOffset=transform.InverseTransformPoint(WandTipWorldPosition);
            transform.SetPositionAndRotation(CalibratedScreenAim.GripForTip(
                viewCamera,point,1.55f,worldRotation,localTipOffset),worldRotation);
        }

        private static readonly bool traceMotion = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-motion-trace")>=0;
        private float nextTraceTime, traceStartedAt = -1f;
        private void TraceMotion(MotionPacket packet)
        {
            if (!traceMotion) return;
            if (traceStartedAt<0) traceStartedAt=Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup<nextTraceTime || Time.realtimeSinceStartup-traceStartedAt>180) return;
            nextTraceTime=Time.realtimeSinceStartup+.1f;
            Debug.Log("MOTION_TRACE "+JsonUtility.ToJson(packet)+" offset="+browser.Offset.ToString("F3")+
                " direction="+transform.up.ToString("F3")+" tip="+transform.parent.InverseTransformPoint(WandTipWorldPosition).ToString("F3"));
        }

        public static Vector3 GripAssist(Quaternion relativeRotation, Vector2 reach)
        {
            // The screen normal stays continuous when device Euler angles cross their
            // +/-90-degree representation boundary. Unlike the phone's top edge it
            // still has a useful sideways/upwards component while the phone is raised.
            // This is virtual hand translation, not a replacement rotation mode.
            var normal=relativeRotation.normalized*Vector3.forward;
            return new Vector3(normal.x*Mathf.Clamp(reach.x,0,1),
                normal.y*Mathf.Clamp(reach.y,0,1),0);
        }

        public void Recenter()
        {
            if (TryGetLatestPacket(out var current)) {browser.Recenter(current);stableRotation.Recenter(current,jitterSmoothing);}
            else {browser.Reset();stableRotation.Reset();}
            ResetVisualPose();
        }

        private void ResetVisualPose()
        {
            neutralPosition = neutralGripPosition;
            transform.localPosition = neutralPosition;
            transform.localRotation = NeutralWandRotation;
            hasPose = false;
            hasScreenPose = false;
            screenPoint=screenGoal=screenAimAnchor;
            screenRotation=screenRotationGoal=Quaternion.identity;
            lastSequence = -1;
            lastSampleTime = -1d;
            lastCalibrationId = -1;
            virtualVelocity = Vector3.zero;
            visualSpeed = 0f;
            trail?.Clear();
        }

        private bool TryGetFreshPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) &&
                receiver.IsFresh(sample) && (packet = sample.Packet) != null && packet.type == "browser-motion";
        }

        private void OnCalibrationRequested(string requestedPlayerId)
        {
            if (requestedPlayerId != playerId) return;
            browser.Reset();
            stableRotation.Reset();
            ResetVisualPose();
        }

        private void CreateVisuals(Color color, int layer, GameObject modelPrefab, bool mirrorModelX)
        {
            if (wandVisual != null || wandModelInstance != null) return;
            if (modelPrefab != null)
            {
                var mirrorRoot = new GameObject(playerId + " Wand Model Root");
                mirrorRoot.transform.SetParent(transform, false);
                modelMirrorRoot=mirrorRoot.transform;
                SetModelMirrored(mirrorModelX);
                wandModelInstance = Instantiate(modelPrefab, modelMirrorRoot, false);
                wandModelInstance.name = playerId + " Custom Wand";
                SetLayerRecursively(wandModelInstance, layer);
                wandTip = FindChildByName(wandModelInstance.transform, "WandAxisTip");
                if (wandTip == null)
                    Debug.LogWarning($"Custom wand prefab for {playerId} has no WandAxisTip marker; using the standard tip offset.");
            }
            else
            {
                wandVisual = CarvedWandVisual.Create(transform, playerId + " Carved Wand", wandLength, wandRadius, layer);
            }

            if (wandTip == null)
            {
                var tip = new GameObject($"{playerId} Wand Tip");
                // The logical tip and the carved mesh end at the same local height.
                tip.transform.SetParent(transform, false);
                tip.transform.localPosition = new Vector3(0f, wandLength, 0f);
                wandTip = tip.transform;
                SetLayerRecursively(tip, layer);
            }

            trail = wandTip.GetComponent<TrailRenderer>();
            if (trail == null) trail = wandTip.gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.045f;
            trail.endWidth = 0.008f;
            trailMaterial = new Material(Shader.Find("Sprites/Default"));
            trail.sharedMaterial = trailMaterial;
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        private static Transform FindChildByName(Transform root, string childName)
        {
            foreach (Transform child in root)
            {
                if (child.name == childName) return child;
                var nested = FindChildByName(child, childName);
                if (nested != null) return nested;
            }
            return null;
        }

        private void SetVisualState(bool connected, bool tracking)
        {
            // Keep the warm wood material in every connection state; status is in the HUD.
            if (trail != null) trail.emitting = connected && tracking;
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
        }
    }
}
