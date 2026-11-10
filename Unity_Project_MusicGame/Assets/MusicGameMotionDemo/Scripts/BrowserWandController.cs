using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>
    /// Drives the PC wand from browser IMU data. Offsets are bounded game motion,
    /// not measured physical positions. Rotation and translation keep separate inputs.
    /// </summary>
    public sealed class BrowserWandController : MonoBehaviour, IMotionGestureSource
    {
        [SerializeField] private UdpReceiver receiver;
        [SerializeField] private string playerId = "P1";
        [SerializeField, Min(0.01f)] private float positionScale = 1f;
        [SerializeField, Min(0.1f)] private float positionRadius = 4.35f;
        [SerializeField, Min(0.1f)] private float wandLength = 0.96f;
        [SerializeField, Min(0.01f)] private float wandRadius = 0.045f;
        [SerializeField] private Vector3 neutralGripPosition = new Vector3(0f, -0.42f, 1.55f);
        [SerializeField, Min(0f)] private float positionSmoothing = 18f;
        [SerializeField, Min(0f)] private float rotationSmoothing = 20f;

        private readonly BrowserPoseMapper browser = new BrowserPoseMapper();
        private string inputStream;
        public bool BrowserHasAcceleration => browser.HasAcceleration;
        private CarvedWandVisual wandVisual;
        private Material trailMaterial;
        private Transform wandTip;
        private TrailRenderer trail;
        private Vector3 neutralPosition;
        private Vector3 virtualVelocity;
        private Vector3 lastPosition;
        private long lastSequence = -1;
        private long latestMotionSequence = -1;
        private long latestCastEventId = -1;
        private float lastUpdateDelta = 1f / 60f;
        private float visualSpeed;
        private bool hasPose;
        private int lastCalibrationId = -1;
        private double lastSampleTime = -1d;

        public float Speed => visualSpeed;
        public bool IsConnected => TryGetFreshPacket(out _);
        public Vector3 CurrentDirection => transform.up;
        public Vector3 VirtualOriginPosition => transform.localPosition;
        public Vector3 VirtualDisplacement => transform.localPosition - neutralPosition;
        public Vector3 VirtualVelocity => virtualVelocity;
        public Vector3 LatestLinearAcceleration => Vector3.zero;
        public Vector2 LatestPlanarAcceleration => new Vector2(virtualVelocity.x, virtualVelocity.y);
        public long LatestMotionSequence => latestMotionSequence;
        public long LatestCastSequence => latestCastEventId;
        public Vector3 WandTipWorldPosition => wandTip != null ? wandTip.position : transform.position;
        public bool HasLinearAcceleration => false;

        public bool TryGetLatestPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) &&
                   (packet = sample.Packet) != null;
        }

        public void Configure(UdpReceiver source, string id, Color color, int layer, Camera camera)
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            receiver = source;
            playerId = id;
            neutralPosition = neutralGripPosition;
            transform.localPosition = neutralPosition;
            CreateVisuals(color, layer);
            if (receiver != null) receiver.CalibrationRequested += OnCalibrationRequested;
        }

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
                browser.Step(Time.unscaledDeltaTime,true);
            }
            else browser.Step(Time.unscaledDeltaTime,false);
            while (receiver != null && receiver.TryConsumeCast(playerId, out var castPacket))
                latestCastEventId = castPacket.eventId != 0 ? castPacket.eventId : castPacket.clientTimestamp;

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
                trail?.Clear();
            }

            var targetPosition = neutralPosition + Vector3.ClampMagnitude(browser.Offset * positionScale, positionRadius);
            var targetRotation = browser.Rotation.normalized;
            if (!hasPose)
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

            SetVisualState(true, true);
        }

        public void Recenter()
        {
            if (TryGetLatestPacket(out var current)) browser.Recenter(current);
            else browser.Reset();
            ResetVisualPose();
        }

        private void ResetVisualPose()
        {
            neutralPosition = neutralGripPosition;
            transform.localPosition = neutralPosition;
            transform.localRotation = Quaternion.identity;
            hasPose = false;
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
            ResetVisualPose();
        }

        private void CreateVisuals(Color color, int layer)
        {
            if (wandVisual != null) return;
            wandVisual = CarvedWandVisual.Create(transform, playerId + " Carved Wand", wandLength, wandRadius, layer);

            var tip = new GameObject($"{playerId} Wand Tip");
            // The logical tip and the carved mesh end at the same local height.
            tip.transform.SetParent(transform, false);
            tip.transform.localPosition = new Vector3(0f, wandLength, 0f);
            wandTip = tip.transform;
            SetLayerRecursively(tip, layer);
            trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.045f;
            trail.endWidth = 0.008f;
            trailMaterial = new Material(Shader.Find("Sprites/Default"));
            trail.sharedMaterial = trailMaterial;
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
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
