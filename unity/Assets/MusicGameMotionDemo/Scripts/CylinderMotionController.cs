using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>
    /// Maps a phone's orientation and short-term linear acceleration to a cylinder.
    /// The cylinder's origin is a damped virtual position on a front hemisphere;
    /// it deliberately represents expressive motion, not real-world tracking.
    /// </summary>
    public sealed class CylinderMotionController : MonoBehaviour, IMotionGestureSource
    {
        [SerializeField] private UdpReceiver receiver;
        [SerializeField] private string playerId = "P1";
        [SerializeField] private float sphereRadius = 1.5f;
        [SerializeField] private float smoothing = 15f;
        [Header("First-person view placement")]
        [SerializeField] private Vector3 viewPositionOffset = new Vector3(0f, -1.65f, 4.02f);
        [Header("Virtual position (short-term acceleration mapping)")]
        [SerializeField] private bool enableVirtualPosition = true;
        [SerializeField] private float positionHemisphereRadius = 4.35f;
        [SerializeField] private float accelerationDeadZone = 0.85f;
        [SerializeField] private float accelerationSensitivity = 5f;
        [SerializeField] private float maxVirtualSpeed = 8.5f;
        [SerializeField] private float velocityDamping = 2.8f;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private TrailRenderer tipTrail;
        [SerializeField] private Color disconnectedColor = new Color(0.25f, 0.28f, 0.34f);
        [SerializeField] private Color slowColor = new Color(0.18f, 0.55f, 1f);
        [SerializeField] private Color fastColor = new Color(1f, 0.25f, 0.08f);

        private Quaternion baseline;
        private Quaternion currentRotation;
        private Quaternion previousTargetRotation;
        private bool hasBaseline;
        private bool hasTarget;
        private float visualSpeed;
        private Material material;
        private Vector3 virtualLocalPosition;
        private Vector3 virtualVelocity;
        private long lastIntegratedSequence = -1;
        private long lastMotionTimestamp;
        private Vector3 latestLinearAcceleration;
        private Vector2 latestPlanarAcceleration;
        private long latestMotionSequence = -1;

        public float Speed => visualSpeed;
        public bool IsConnected => receiver != null && receiver.TryGetSample(playerId, out var sample) && receiver.IsFresh(sample);
        public Vector3 CurrentDirection => transform.up;
        public Vector3 VirtualOriginPosition => transform.localPosition;
        public Vector3 VirtualDisplacement => transform.localPosition - GetClampedViewPosition(viewPositionOffset);
        public Vector3 VirtualVelocity => virtualVelocity;
        public Vector3 LatestLinearAcceleration => latestLinearAcceleration;
        public Vector2 LatestPlanarAcceleration => latestPlanarAcceleration;
        public long LatestMotionSequence => latestMotionSequence;
        public long LatestCastSequence => -1;
        public Vector3 WandTipWorldPosition => transform.position;
        public bool HasLinearAcceleration => receiver != null && receiver.TryGetSample(playerId, out var sample) && sample.Packet?.acceleration?.available == true;
        public bool TryGetLatestPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) && (packet = sample.Packet) != null;
        }

        public void Configure(UdpReceiver source, string id, float radius, Renderer renderer, TrailRenderer trail)
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            receiver = source;
            playerId = id;
            sphereRadius = radius;
            bodyRenderer = renderer;
            tipTrail = trail;
            // Bootstrap gives each cylinder its own material instance.
            material = bodyRenderer != null ? bodyRenderer.sharedMaterial : null;
            if (material != null) slowColor = material.color;
            if (isActiveAndEnabled && receiver != null) receiver.CalibrationRequested += OnCalibrationRequested;
        }

        /// <summary>Sets the neutral position of the cylinder relative to its player's view origin.</summary>
        public void SetViewPositionOffset(Vector3 offset)
        {
            viewPositionOffset = offset;
            transform.localPosition = GetClampedViewPosition(viewPositionOffset + virtualLocalPosition);
        }

        /// <summary>Sets the radius of the front hemisphere centered at the player's view origin.</summary>
        public void SetPositionHemisphereRadius(float radius)
        {
            positionHemisphereRadius = Mathf.Max(0.1f, radius);
            transform.localPosition = GetClampedViewPosition(viewPositionOffset + virtualLocalPosition);
        }

        public void SetPositionResponse(float sensitivity, float damping)
        {
            accelerationSensitivity = Mathf.Max(0f, sensitivity);
            velocityDamping = Mathf.Max(0f, damping);
        }

        private void Awake()
        {
            currentRotation = transform.localRotation;
            previousTargetRotation = currentRotation;
            if (bodyRenderer != null) material = bodyRenderer.material;
        }

        private void OnEnable()
        {
            if (receiver != null) receiver.CalibrationRequested += OnCalibrationRequested;
        }

        private void OnDisable()
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
        }

        private void Update()
        {
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || !receiver.IsFresh(sample) || sample.Packet == null)
            {
                virtualVelocity = Vector3.zero;
                lastMotionTimestamp = 0;
                SetVisualState(false, 0f);
                return;
            }
            var deviceRotation = DeviceOrientationToQuaternion(sample.Packet);
            if (!hasBaseline)
            {
                baseline = deviceRotation;
                hasBaseline = true;
            }
            var relative = Quaternion.Inverse(baseline) * deviceRotation;
            UpdateVirtualPosition(sample.Packet, relative, Time.deltaTime);
            var targetDirection = relative * Vector3.up;
            var targetRotation = Quaternion.FromToRotation(Vector3.up, targetDirection);
            if (!hasTarget)
            {
                currentRotation = targetRotation;
                previousTargetRotation = targetRotation;
                hasTarget = true;
            }
            var delta = targetRotation * Quaternion.Inverse(previousTargetRotation);
            delta.ToAngleAxis(out var angleDegrees, out var axis);
            if (angleDegrees > 180f) angleDegrees -= 360f;
            var angularVelocity = axis * (angleDegrees * Mathf.Deg2Rad / Mathf.Max(Time.deltaTime, 0.0001f));
            var targetSpeed = Vector3.Cross(angularVelocity, targetDirection).magnitude * sphereRadius;
            visualSpeed = Mathf.Lerp(visualSpeed, Mathf.Min(targetSpeed, 12f), 1f - Mathf.Exp(-10f * Time.deltaTime));
            currentRotation = Quaternion.Slerp(currentRotation, targetRotation, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
            transform.localRotation = currentRotation;
            previousTargetRotation = targetRotation;
            SetVisualState(true, visualSpeed);
        }

        public void Calibrate()
        {
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || sample.Packet == null) return;
            baseline = DeviceOrientationToQuaternion(sample.Packet);
            hasBaseline = true;
            hasTarget = false;
            visualSpeed = 0f;
            virtualLocalPosition = Vector3.zero;
            virtualVelocity = Vector3.zero;
            latestLinearAcceleration = Vector3.zero;
            latestPlanarAcceleration = Vector2.zero;
            latestMotionSequence = -1;
            lastIntegratedSequence = -1;
            lastMotionTimestamp = 0;
            currentRotation = Quaternion.identity;
            transform.localRotation = Quaternion.identity;
            tipTrail?.Clear();
            transform.localPosition = GetClampedViewPosition(viewPositionOffset);
        }

        private void OnCalibrationRequested(string requestedPlayerId)
        {
            if (requestedPlayerId == playerId) Calibrate();
        }

        // W3C orientation order: alpha(Z), beta(X), gamma(Y). W3C beta's
        // positive front/back convention is opposite to Unity's local +X
        // rotation for this scene, so beta is intentionally negated here.
        // Calibration removes the initial pose.
        private static Quaternion DeviceOrientationToQuaternion(MotionPacket packet)
        {
            var q = Quaternion.AngleAxis(packet.alpha, Vector3.forward)
                    * Quaternion.AngleAxis(-packet.beta, Vector3.right)
                    * Quaternion.AngleAxis(packet.gamma, Vector3.up);
            return q * Quaternion.AngleAxis(-packet.screenAngle, Vector3.forward);
        }

        private void UpdateVirtualPosition(MotionPacket packet, Quaternion relativeRotation, float deltaTime)
        {
            if (!enableVirtualPosition)
            {
                transform.localPosition = GetClampedViewPosition(viewPositionOffset);
                return;
            }

            deltaTime = Mathf.Clamp(deltaTime, 0f, 0.05f);
            var frameDeltaTime = deltaTime;
            if (packet.seq != lastIntegratedSequence)
            {
                if (lastMotionTimestamp > 0 && packet.clientTimestamp > lastMotionTimestamp)
                {
                    frameDeltaTime = Mathf.Clamp((packet.clientTimestamp - lastMotionTimestamp) / 1000f, 0.005f, 0.08f);
                }
                lastIntegratedSequence = packet.seq;
                lastMotionTimestamp = packet.clientTimestamp;

                var localAcceleration = GetLinearAcceleration(packet);
                latestLinearAcceleration = localAcceleration;
                // Phone accelerometers report the inertial reaction of the device;
                // negate it so a physical right/up swing moves the wand right/up.
                var worldAcceleration = -(relativeRotation * localAcceleration);
                var magnitude = worldAcceleration.magnitude;
                if (magnitude <= accelerationDeadZone) worldAcceleration = Vector3.zero;
                else worldAcceleration *= (magnitude - accelerationDeadZone) / magnitude;
                latestPlanarAcceleration = new Vector2(worldAcceleration.x, worldAcceleration.y);
                latestMotionSequence = packet.seq;

                virtualVelocity += worldAcceleration * accelerationSensitivity * frameDeltaTime;
                virtualVelocity = Vector3.ClampMagnitude(virtualVelocity, maxVirtualSpeed);
            }

            // Damping stops residual velocity, but deliberately does not pull the
            // wand back to its neutral position: it remains where the player left it.
            virtualVelocity *= Mathf.Exp(-velocityDamping * deltaTime);
            virtualLocalPosition += virtualVelocity * deltaTime;
            virtualLocalPosition = Vector3.ClampMagnitude(virtualLocalPosition, positionHemisphereRadius);
            var neutralPosition = GetClampedViewPosition(viewPositionOffset);
            var position = GetClampedViewPosition(neutralPosition + virtualLocalPosition);
            // Remove invisible radial motion and boundary wind-up: the next frame starts
            // from the displayed position, not an unconstrained point behind the surface.
            virtualLocalPosition = position - neutralPosition;
            virtualVelocity = Vector3.ProjectOnPlane(virtualVelocity, position.normalized);
            if (position.z <= positionHemisphereRadius * 0.45f + 0.001f && virtualVelocity.z < 0f)
                virtualVelocity = Vector3.zero;
            transform.localPosition = position;
        }

        private static Vector3 GetLinearAcceleration(MotionPacket packet)
        {
            var source = packet.acceleration;
            if (source == null || !source.available) return Vector3.zero;
            // W3C DeviceMotion: x=right, y=phone top, z=out of screen.
            // Unity's forward convention is opposite to the screen-out axis.
            return new Vector3(source.x, source.y, -source.z);
        }

        private Vector3 GetClampedViewPosition(Vector3 position)
        {
            var radius = Mathf.Max(0.1f, positionHemisphereRadius);
            if (position.sqrMagnitude < 0.0001f) position = new Vector3(0f, -0.38f, 0.925f);
            var direction = position.normalized;
            // Keep the complete wand in the lower quarter of each half-screen.
            direction.x = Mathf.Clamp(direction.x, -0.30f, 0.30f);
            direction.y = Mathf.Clamp(direction.y, -0.50f, -0.28f);
            direction.z = Mathf.Max(direction.z, 0.78f);
            direction.Normalize();
            return direction * radius;
        }

        private void SetVisualState(bool connected, float speed)
        {
            if (material != null) material.color = connected ? Color.Lerp(slowColor, fastColor, Mathf.InverseLerp(0f, 6f, speed)) : disconnectedColor;
            if (tipTrail != null)
            {
                tipTrail.emitting = connected;
                tipTrail.time = connected ? Mathf.Lerp(0.05f, 0.7f, Mathf.InverseLerp(0f, 7f, speed)) : 0f;
            }
        }
    }
}
