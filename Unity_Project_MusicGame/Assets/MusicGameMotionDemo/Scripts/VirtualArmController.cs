using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>
    /// Drives a right arm and wand from phone orientation. Position is generated
    /// by a constrained two-bone IK chain; accelerometer data is not required.
    /// </summary>
    public sealed class VirtualArmController : MonoBehaviour, IMotionGestureSource
    {
        [SerializeField] private UdpReceiver receiver;
        [SerializeField] private string playerId = "P1";
        [Header("First-person right arm placement")]
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.32f, -1.0f, 0.45f);
        [SerializeField, Min(0.1f)] private float upperArmLength = 0.78f;
        [SerializeField, Min(0.1f)] private float forearmLength = 1.05f;
        [SerializeField, Min(0.1f)] private float wristReach = 1.68f;
        // Positive X places the right elbow outside the body. This pole is
        // paired with the neutral wrist direction below so that the forearm
        // is vertical in the calibrated ready pose.
        [SerializeField] private Vector3 elbowPoleDirection = new Vector3(0.41f, -0.34f, 0.85f);
        [SerializeField, Min(0.1f)] private float wandLength = 0.84f;
        [SerializeField, Min(0.01f)] private float wandRadius = 0.09f;
        [Header("Pose response")]
        [SerializeField, Min(0f)] private float positionSmoothing = 14f;
        [SerializeField, Min(0f)] private float rotationSmoothing = 16f;
        [SerializeField, Range(-0.95f, 0.95f)] private float minimumForward = 0.32f;
        [SerializeField, Range(0.05f, 1f)] private float maximumSide = 0.82f;
        [SerializeField, Range(-0.95f, 0.95f)] private float minimumHeight = -0.85f;
        [SerializeField, Range(-0.2f, 0.95f)] private float maximumHeight = 0.95f;
        [SerializeField] private Color armColor = new Color(0.18f, 0.55f, 1f);

        // This is the neutral wrist direction from the shoulder, not a wand
        // direction. With the default limb lengths it places the elbow to the
        // right/front and makes the solved forearm (and therefore the wand)
        // point exactly upward in the calibrated ready salute.
        private readonly Vector3 neutralForearmDirection = new Vector3(0.149f, 0.940f, 0.307f);
        private Quaternion baseline;
        private Quaternion previousRelative = Quaternion.identity;
        private bool hasBaseline;
        private bool hasPose;
        private long lastSequence = -1;
        private long lastTimestamp;
        private Vector3 wristPosition;
        private Vector3 elbowPosition;
        private Vector3 wandDirection = Vector3.up;
        private Vector3 angularVelocity;
        private Vector2 latestGestureVector;
        private long latestMotionSequence = -1;
        private float visualSpeed;
        private float lastUpdateDelta;
        private GameObject upperArm;
        private GameObject forearm;
        private GameObject hand;
        private GameObject handVisual;
        private GameObject wand;
        private TrailRenderer wandTrail;
        private Material armMaterial;
        private Material wandMaterial;

        public float Speed => visualSpeed;
        public bool IsConnected => receiver != null && receiver.TryGetSample(playerId, out var sample) && receiver.IsFresh(sample);
        public Vector3 CurrentDirection => wandDirection;
        public Vector3 VirtualOriginPosition => wristPosition;
        public Vector3 VirtualDisplacement => wristPosition - GetNeutralWristPosition();
        public Vector3 VirtualVelocity => angularVelocity * wristReach;
        public Vector3 LatestLinearAcceleration => Vector3.zero;
        public Vector2 LatestPlanarAcceleration => latestGestureVector;
        public long LatestMotionSequence => latestMotionSequence;
        public bool HasLinearAcceleration => false;

        public bool TryGetLatestPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) && (packet = sample.Packet) != null;
        }

        public void Configure(UdpReceiver source, string id, Color color, int layer)
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            receiver = source;
            playerId = id;
            armColor = color;
            armMaterial = CreateMaterial(color);
            wandMaterial = CreateMaterial(Color.Lerp(color, Color.white, 0.22f));
            SetLayerRecursively(gameObject, layer);
            CreateVisuals(layer);
            if (receiver != null) receiver.CalibrationRequested += OnCalibrationRequested;
        }

        private void Awake()
        {
            lastUpdateDelta = 1f / 60f;
        }

        private void OnDestroy()
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
        }

        private void Update()
        {
            lastUpdateDelta = Mathf.Clamp(Time.deltaTime, 0.005f, 0.08f);
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || !receiver.IsFresh(sample) || sample.Packet == null)
            {
                angularVelocity = Vector3.zero;
                visualSpeed = Mathf.Lerp(visualSpeed, 0f, 1f - Mathf.Exp(-8f * lastUpdateDelta));
                SetVisualState(false);
                return;
            }

            var deviceRotation = DeviceOrientationToQuaternion(sample.Packet);
            if (!hasBaseline)
            {
                baseline = deviceRotation;
                hasBaseline = true;
            }

            var relative = Quaternion.Inverse(baseline) * deviceRotation;
            if (sample.Packet.seq != lastSequence)
            {
                var sampleDelta = lastUpdateDelta;
                if (lastTimestamp > 0 && sample.Packet.clientTimestamp > lastTimestamp)
                    sampleDelta = Mathf.Clamp((sample.Packet.clientTimestamp - lastTimestamp) / 1000f, 0.005f, 0.08f);
                var delta = relative * Quaternion.Inverse(previousRelative);
                delta.ToAngleAxis(out var angleDegrees, out var axis);
                if (angleDegrees > 180f) angleDegrees -= 360f;
                var rawAngularVelocity = axis * (angleDegrees * Mathf.Deg2Rad / sampleDelta);
                var blend = 1f - Mathf.Exp(-18f * sampleDelta);
                angularVelocity = Vector3.Lerp(angularVelocity, rawAngularVelocity, blend);
                latestGestureVector = new Vector2(angularVelocity.x, angularVelocity.y);
                latestMotionSequence = sample.Packet.seq;
                previousRelative = relative;
                lastSequence = sample.Packet.seq;
                lastTimestamp = sample.Packet.clientTimestamp;
            }

            var targetDirection = ClampWristDirection(relative * neutralForearmDirection);
            var targetWrist = shoulderOffset + targetDirection * wristReach;
            if (!hasPose)
            {
                wristPosition = targetWrist;
                hasPose = true;
            }
            else
            {
                var positionBlend = 1f - Mathf.Exp(-positionSmoothing * lastUpdateDelta);
                wristPosition = Vector3.Lerp(wristPosition, targetWrist, positionBlend);
            }

            SolveArm(wristPosition, out elbowPosition);
            // The wand follows the solved forearm through the hand. Its neutral
            // upward pose therefore comes from the arm joint configuration.
            var targetWandDirection = (wristPosition - elbowPosition).normalized;
            var directionBlend = 1f - Mathf.Exp(-rotationSmoothing * lastUpdateDelta);
            wandDirection = Vector3.Slerp(wandDirection, targetWandDirection, directionBlend).normalized;
            visualSpeed = Mathf.Lerp(visualSpeed, Mathf.Min(angularVelocity.magnitude * 0.32f, 12f), 1f - Mathf.Exp(-10f * lastUpdateDelta));
            UpdateVisuals();
            SetVisualState(true);
        }

        public void Calibrate()
        {
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || sample.Packet == null) return;
            baseline = DeviceOrientationToQuaternion(sample.Packet);
            previousRelative = Quaternion.identity;
            hasBaseline = true;
            hasPose = false;
            lastSequence = -1;
            lastTimestamp = 0;
            latestMotionSequence = -1;
            angularVelocity = Vector3.zero;
            latestGestureVector = Vector2.zero;
            visualSpeed = 0f;
            wandDirection = Vector3.up;
            wandTrail?.Clear();
        }

        private void OnCalibrationRequested(string requestedPlayerId)
        {
            if (requestedPlayerId == playerId) Calibrate();
        }

        private void SolveArm(Vector3 targetWrist, out Vector3 targetElbow)
        {
            var shoulder = shoulderOffset;
            var toWrist = targetWrist - shoulder;
            var distance = Mathf.Clamp(toWrist.magnitude, Mathf.Abs(upperArmLength - forearmLength) + 0.02f, upperArmLength + forearmLength - 0.02f);
            var axis = toWrist.sqrMagnitude > 0.0001f ? toWrist.normalized : Vector3.forward;
            var wrist = shoulder + axis * distance;
            var pole = Vector3.ProjectOnPlane(elbowPoleDirection, axis);
            if (pole.sqrMagnitude < 0.0001f) pole = Vector3.Cross(axis, Vector3.up);
            pole.Normalize();
            var along = (upperArmLength * upperArmLength + distance * distance - forearmLength * forearmLength) / (2f * distance);
            var height = Mathf.Sqrt(Mathf.Max(0f, upperArmLength * upperArmLength - along * along));
            targetElbow = shoulder + axis * along + pole * height;
            wristPosition = wrist;
        }

        private Vector3 ClampWristDirection(Vector3 direction)
        {
            if (direction.sqrMagnitude < 0.0001f) direction = neutralForearmDirection;
            direction.Normalize();
            direction.x = Mathf.Clamp(direction.x, -0.45f, maximumSide);
            direction.y = Mathf.Clamp(direction.y, minimumHeight, maximumHeight);
            // Permit the vertical ready pose (z = 0), but keep lower/backward
            // poses in front of the first-person camera.
            if (direction.z < minimumForward && direction.y < 0.65f)
                direction.z = minimumForward;
            return direction.normalized;
        }

        private Vector3 GetNeutralWristPosition() => shoulderOffset + neutralForearmDirection.normalized * wristReach;

        private void CreateVisuals(int layer)
        {
            if (upperArm != null) return;
            upperArm = CreateSegment("Right Upper Arm", armMaterial, layer);
            forearm = CreateSegment("Right Forearm", armMaterial, layer);
            hand = new GameObject("Right Hand");
            hand.transform.SetParent(transform, false);
            SetLayerRecursively(hand, layer);
            handVisual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            handVisual.name = "Right Hand Mesh";
            handVisual.transform.SetParent(hand.transform, false);
            handVisual.transform.localScale = Vector3.one * 0.16f;
            handVisual.GetComponent<Renderer>().sharedMaterial = armMaterial;
            SetLayerRecursively(handVisual, layer);
            wand = CreateSegment("Wand", wandMaterial, layer);
            wand.transform.SetParent(hand.transform, false);
            wand.transform.localPosition = new Vector3(0f, wandLength * 0.5f, 0f);
            wand.transform.localRotation = Quaternion.identity;
            wand.transform.localScale = new Vector3(wandRadius * 2f, wandLength * 0.5f, wandRadius * 2f);
            var tip = new GameObject("Wand Tip Trail");
            tip.transform.SetParent(wand.transform, false);
            tip.transform.localPosition = new Vector3(0f, wandLength * 0.5f, 0f);
            SetLayerRecursively(tip, layer);
            wandTrail = tip.AddComponent<TrailRenderer>();
            wandTrail.time = 0.15f;
            wandTrail.startWidth = 0.085f;
            wandTrail.endWidth = 0.008f;
            wandTrail.material = new Material(Shader.Find("Sprites/Default"));
            wandTrail.startColor = armColor;
            wandTrail.endColor = new Color(armColor.r, armColor.g, armColor.b, 0f);
        }

        private GameObject CreateSegment(string name, Material material, int layer)
        {
            var segment = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            segment.name = name;
            segment.transform.SetParent(transform, false);
            segment.GetComponent<Renderer>().sharedMaterial = material;
            SetLayerRecursively(segment, layer);
            return segment;
        }

        private void UpdateVisuals()
        {
            SetSegment(upperArm, shoulderOffset, elbowPosition, wandRadius * 0.88f);
            SetSegment(forearm, elbowPosition, wristPosition, wandRadius * 0.78f);
            hand.transform.localPosition = wristPosition;
            hand.transform.localRotation = Quaternion.FromToRotation(Vector3.up, wandDirection);
        }

        private static void SetSegment(GameObject segment, Vector3 start, Vector3 end, float radius)
        {
            if (segment == null) return;
            var delta = end - start;
            var length = Mathf.Max(delta.magnitude, 0.001f);
            segment.transform.localPosition = (start + end) * 0.5f;
            segment.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta / length);
            segment.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
        }

        private void SetVisualState(bool connected)
        {
            if (armMaterial != null) armMaterial.color = connected ? Color.Lerp(armColor, Color.red, Mathf.InverseLerp(0f, 8f, visualSpeed)) : Color.gray;
            if (wandMaterial != null) wandMaterial.color = connected ? Color.Lerp(Color.Lerp(armColor, Color.white, 0.22f), Color.red, Mathf.InverseLerp(0f, 8f, visualSpeed)) : Color.gray;
            if (wandTrail != null)
            {
                wandTrail.emitting = connected;
                wandTrail.time = connected ? Mathf.Lerp(0.05f, 0.65f, Mathf.InverseLerp(0f, 8f, visualSpeed)) : 0f;
            }
        }

        private static Material CreateMaterial(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            var material = new Material(shader) { color = color };
            return material;
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
        }

        private static Quaternion DeviceOrientationToQuaternion(MotionPacket packet)
        {
            var q = Quaternion.AngleAxis(packet.alpha, Vector3.forward)
                    * Quaternion.AngleAxis(-packet.beta, Vector3.right)
                    * Quaternion.AngleAxis(packet.gamma, Vector3.up);
            return q * Quaternion.AngleAxis(-packet.screenAngle, Vector3.forward);
        }
    }
}
