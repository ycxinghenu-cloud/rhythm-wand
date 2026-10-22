using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>
    /// Visualizes an Android ARCore phone pose as a floating hand/glove and
    /// wand. The phone app sends a relative pose in metres and a quaternion;
    /// no arm IK or fixed wrist angle is applied here.
    /// </summary>
    public sealed class ArPoseWandController : MonoBehaviour, IMotionGestureSource
    {
        [SerializeField] private UdpReceiver receiver;
        [SerializeField] private string playerId = "P1";
        [SerializeField, Min(0.01f)] private float positionScale = 1f;
        [SerializeField, Min(0.1f)] private float positionRadius = 4.35f;
        [SerializeField, Min(0.1f)] private float wandLength = 1.2f;
        [SerializeField, Min(0.01f)] private float wandRadius = 0.09f;
        [SerializeField] private Vector3 neutralGripPosition = new Vector3(0f, -0.42f, 1.55f);
        [SerializeField, Min(0f)] private float positionSmoothing = 18f;
        [SerializeField, Min(0f)] private float rotationSmoothing = 20f;

        private Camera viewCamera;
        private Material handMaterial;
        private Material wandMaterial;
        private GameObject hand;
        private GameObject wand;
        private GameObject directionAxis;
        private Transform wandTip;
        private TrailRenderer trail;
        private Vector3 neutralPosition;
        private Vector3 virtualVelocity;
        private Vector3 latestPosition;
        private Quaternion latestRotation = Quaternion.identity;
        private Vector3 lastPosition;
        private Quaternion lastRotation = Quaternion.identity;
        private long lastSequence = -1;
        private long latestMotionSequence = -1;
        private long latestCastEventId = -1;
        private float lastUpdateDelta = 1f / 60f;
        private float visualSpeed;
        private bool hasPose;
        private Vector3 referencePosition;
        private Quaternion referenceRotation = Quaternion.identity;
        private bool recenterOnNextPose;
        private int lastTrackingRevision = -1;
        private double lastSampleTime = -1d;

        public float Speed => visualSpeed;
        // Connected means the UDP stream is alive. A short ARCore recovery is
        // shown as a dim/held wand, not as a false network disconnect.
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
            viewCamera = camera;
            handMaterial = CreateMaterial(Color.Lerp(color, Color.white, 0.18f));
            wandMaterial = CreateMaterial(Color.Lerp(color, Color.white, 0.38f));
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
        }

        private void Update()
        {
            lastUpdateDelta = Mathf.Clamp(Time.deltaTime, 0.005f, 0.08f);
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

            if (!IsTrackingPacket(packet))
            {
                virtualVelocity = Vector3.zero;
                visualSpeed = Mathf.Lerp(visualSpeed, 0f, 1f - Mathf.Exp(-14f * lastUpdateDelta));
                SetVisualState(true, false);
                return;
            }

            if (recenterOnNextPose)
            {
                referencePosition = RawPosition(packet);
                referenceRotation = RawRotation(packet);
                recenterOnNextPose = false;
            }
            if (packet.trackingRevision != lastTrackingRevision)
            {
                lastTrackingRevision = packet.trackingRevision;
                lastSequence = -1;
                lastSampleTime = -1d;
                virtualVelocity = Vector3.zero;
                visualSpeed = 0f;
                trail?.Clear();
            }

            var targetPosition = ReadPosition(packet);
            var targetRotation = ReadRotation(packet);
            if (!hasPose)
            {
                transform.localPosition = targetPosition;
                transform.localRotation = targetRotation;
                lastPosition = targetPosition;
                lastRotation = targetRotation;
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

            if (packet.seq != lastSequence)
            {
                var sampleTime = packet.sampleTime > 0d ? packet.sampleTime : packet.clientTimestamp * 0.001d;
                var sampleDelta = sampleTime - lastSampleTime;
                virtualVelocity = lastSequence >= 0 && lastSampleTime >= 0d && sampleDelta > 0d && sampleDelta < 0.5d
                    ? (targetPosition - lastPosition) / Mathf.Max((float)sampleDelta, 0.005f)
                    : Vector3.zero;
                visualSpeed = Mathf.Lerp(visualSpeed, Mathf.Min(virtualVelocity.magnitude, 12f),
                    1f - Mathf.Exp(-10f * lastUpdateDelta));
                lastPosition = targetPosition;
                lastRotation = targetRotation;
                lastSequence = packet.seq;
                lastSampleTime = sampleTime;
                latestMotionSequence = packet.seq;
            }

            UpdateVisuals();
            SetVisualState(true, true);
        }

        public void Recenter()
        {
            // C/V snapshots a local reference so unchanged packets cannot undo it.
            recenterOnNextPose = !TryGetFreshPose(out var packet);
            referencePosition = recenterOnNextPose ? Vector3.zero : RawPosition(packet);
            referenceRotation = recenterOnNextPose ? Quaternion.identity : RawRotation(packet);
            ResetVisualPose();
        }

        private void ResetVisualPose()
        {
            neutralPosition = neutralGripPosition;
            transform.localPosition = neutralPosition;
            transform.localRotation = Quaternion.identity;
            latestPosition = Vector3.zero;
            latestRotation = Quaternion.identity;
            hasPose = false;
            lastSequence = -1;
            lastSampleTime = -1d;
            lastTrackingRevision = -1;
            virtualVelocity = Vector3.zero;
            visualSpeed = 0f;
            trail?.Clear();
        }

        private bool TryGetFreshPacket(out MotionPacket packet)
        {
            packet = null;
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) ||
                !receiver.IsFresh(sample) || sample.Packet == null || sample.Packet.type != "ar-pose" ||
                sample.Packet.posePosition == null || sample.Packet.poseRotation == null)
                return false;
            packet = sample.Packet;
            return true;
        }

        private bool TryGetFreshPose(out MotionPacket packet)
        {
            if (!TryGetFreshPacket(out packet) || !IsTrackingPacket(packet))
            {
                packet = null;
                return false;
            }
            return true;
        }

        private static bool IsTrackingPacket(MotionPacket packet) =>
            packet != null && (string.IsNullOrEmpty(packet.trackingState) ||
                string.Equals(packet.trackingState, "tracking", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(packet.trackingState, "SessionTracking", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(packet.trackingState, "InertialBridge", System.StringComparison.OrdinalIgnoreCase));

        private Vector3 ReadPosition(MotionPacket packet)
        {
            var local = Quaternion.Inverse(referenceRotation) * (RawPosition(packet) - referencePosition) * positionScale + neutralPosition;
            var offset = local - neutralPosition;
            if (offset.magnitude > positionRadius)
                local = neutralPosition + offset.normalized * positionRadius;
            latestPosition = local;
            return local;
        }

        private static Vector3 RawPosition(MotionPacket packet) =>
            new Vector3(packet.posePosition.x, packet.posePosition.y, packet.posePosition.z);

        private Quaternion ReadRotation(MotionPacket packet) =>
            Quaternion.Inverse(referenceRotation) * RawRotation(packet);

        private static Quaternion RawRotation(MotionPacket packet)
        {
            var q = packet.poseRotation;
            var rotation = new Quaternion(q.x, q.y, q.z, q.w);
            var lengthSquared = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
            return lengthSquared < 0.000001f ? Quaternion.identity : rotation.normalized;
        }

        private void OnCalibrationRequested(string requestedPlayerId)
        {
            if (requestedPlayerId != playerId) return;
            // The phone has already zeroed p/q. This event precedes its new pose.
            referencePosition = Vector3.zero;
            referenceRotation = Quaternion.identity;
            recenterOnNextPose = false;
            ResetVisualPose();
        }

        private void CreateVisuals(Color color, int layer)
        {
            if (hand != null) return;
            hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hand.name = $"{playerId} Floating Glove";
            hand.transform.SetParent(transform, false);
            hand.transform.localScale = Vector3.one * 0.22f;
            hand.GetComponent<Renderer>().sharedMaterial = handMaterial;
            SetLayerRecursively(hand, layer);

            wand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wand.name = $"{playerId} AR Wand";
            wand.transform.SetParent(transform, false);
            wand.transform.localPosition = new Vector3(0f, wandLength * 0.5f, 0f);
            wand.transform.localScale = new Vector3(wandRadius * 2f, wandLength * 0.5f, wandRadius * 2f);
            wand.GetComponent<Renderer>().sharedMaterial = wandMaterial;
            SetLayerRecursively(wand, layer);

            directionAxis = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            directionAxis.name = $"{playerId} AR Direction Axis";
            directionAxis.transform.SetParent(transform, false);
            directionAxis.transform.localPosition = new Vector3(0f, wandLength + 0.12f, 0f);
            directionAxis.transform.localScale = new Vector3(0.025f, 0.12f, 0.025f);
            directionAxis.GetComponent<Renderer>().sharedMaterial = CreateMaterial(color);
            SetLayerRecursively(directionAxis, layer);

            var tip = new GameObject($"{playerId} AR Wand Tip");
            // Keep the tip out of the cylinder mesh's nonuniform scale.
            tip.transform.SetParent(transform, false);
            tip.transform.localPosition = new Vector3(0f, wandLength, 0f);
            wandTip = tip.transform;
            SetLayerRecursively(tip, layer);
            trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.075f;
            trail.endWidth = 0.008f;
            trail.material = new Material(Shader.Find("Sprites/Default"));
            trail.startColor = color;
            trail.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        private void UpdateVisuals()
        {
            if (hand == null) return;
            hand.transform.localPosition = Vector3.zero;
            wand.transform.localPosition = new Vector3(0f, wandLength * 0.5f, 0f);
            directionAxis.transform.localPosition = new Vector3(0f, wandLength + 0.12f, 0f);
        }

        private void SetVisualState(bool connected, bool tracking)
        {
            var color = !connected ? Color.gray : (tracking ? Color.white : Color.Lerp(Color.white, Color.gray, 0.45f));
            if (handMaterial != null) handMaterial.color = color;
            if (wandMaterial != null) wandMaterial.color = color;
            if (trail != null) trail.emitting = connected && tracking;
        }

        private static Material CreateMaterial(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            return new Material(shader) { color = color };
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
        }
    }
}
