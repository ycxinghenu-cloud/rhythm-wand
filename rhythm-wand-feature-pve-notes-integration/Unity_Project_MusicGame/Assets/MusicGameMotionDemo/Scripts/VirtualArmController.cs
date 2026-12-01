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
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.24f, -1.05f, 0.35f);
        [SerializeField, Min(0.1f)] private float upperArmLength = 0.95f;
        [SerializeField, Min(0.1f)] private float forearmLength = 1.64f;
        [SerializeField, Min(0.1f)] private float wristReach = 1.86f;
        [Header("Wand-tip screen mapping")]
        [SerializeField, Min(0.5f)] private float targetTipDepth = 1.65f;
        [SerializeField, Range(20f, 90f)] private float horizontalAimAngle = 65f;
        [SerializeField, Range(20f, 80f)] private float verticalAimAngle = 50f;
        [SerializeField, Range(0.1f, 0.49f)] private float horizontalScreenInset = 0.30f;
        [SerializeField, Range(0.1f, 0.49f)] private float upperScreenInset = 0.18f;
        [SerializeField, Range(0.1f, 0.6f)] private float lowerScreenInset = 0.42f;
        // Positive X places the right elbow outside the body. This pole is
        // paired with the neutral wrist direction below so that the forearm
        // sits at roughly 45 degrees to the upright wand in the ready pose.
        [SerializeField] private Vector3 elbowPoleDirection = new Vector3(0.63f, 0.42f, -0.65f);
        [SerializeField, Min(0.1f)] private float wandLength = 0.94f;
        [SerializeField, Min(0.01f)] private float wandRadius = 0.09f;
        [Header("Pose response")]
        [SerializeField, Min(0f)] private float positionSmoothing = 14f;
        [SerializeField, Min(0f)] private float rotationSmoothing = 16f;
        [SerializeField] private Color armColor = new Color(0.18f, 0.55f, 1f);

        [Header("Wrist cast animation")]
        [SerializeField, Range(0f, 90f)] private float readyBendAngle = 45f;
        [SerializeField, Range(0f, 30f)] private float windupExtraAngle = 13f;
        [SerializeField, Min(0.01f)] private float windupDuration = 0.07f;
        [SerializeField, Min(0.01f)] private float strikeDuration = 0.09f;
        [SerializeField, Min(0.01f)] private float recoverDuration = 0.24f;

        // This is the neutral wrist direction from the shoulder, not a wand
        // direction. With the default limb lengths it places the elbow to the
        // right/front while the wrist bend makes the wand point upward in the
        // calibrated ready salute.
        // The calibration posture is an arm extended forward. The 45-degree
        // ready salute is supplied by the wrist bend, not by tilting the whole
        // forearm upward.
        private readonly Vector3 neutralForearmDirection = Vector3.forward;
        private readonly Vector3 neutralWandDirection = Vector3.up;
        private readonly Vector3 neutralBendAxis = Vector3.Cross(Vector3.forward, Vector3.up).normalized;
        private Quaternion baseline;
        private Camera viewCamera;
        private Quaternion previousRelative = Quaternion.identity;
        private bool hasBaseline;
        private bool hasPose;
        private bool wasInputFresh;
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
        private Transform wandTip;
        private TrailRenderer wandTrail;
        private Material armMaterial;
        private Material wandMaterial;

        private enum CastPhase
        {
            Ready,
            Windup,
            Strike,
            Recover
        }

        private CastPhase castPhase = CastPhase.Ready;
        private float castPhaseTime;
        private float bendAngle;
        private bool initializingPose;
        private int wristBranchSign = -1;
        private Vector3 previousBendAxis = Vector3.right;
        private bool hasBendAxis;
        private Vector3 previousElbowPole = Vector3.right;
        private bool hasElbowPole;
        private Vector2 adaptiveScreenOffset;
        private long latestCastEventId = -1;

        public float Speed => visualSpeed;
        public bool IsConnected => receiver != null && receiver.TryGetSample(playerId, out var sample) && receiver.IsFresh(sample);
        public Vector3 CurrentDirection => wandDirection;
        public Vector3 VirtualOriginPosition => wristPosition;
        public Vector3 VirtualDisplacement => wristPosition - GetNeutralWristPosition();
        public Vector3 VirtualVelocity => angularVelocity * wristReach;
        public Vector3 LatestLinearAcceleration => Vector3.zero;
        public Vector2 LatestPlanarAcceleration => latestGestureVector;
        public long LatestMotionSequence => latestMotionSequence;
        public long LatestCastSequence => latestCastEventId;
        public Vector3 WandTipWorldPosition => wandTip != null ? wandTip.position : transform.position;
        public string CastState => castPhase.ToString();
        public bool HasLinearAcceleration => false;

        public bool TryGetLatestPacket(out MotionPacket packet)
        {
            packet = null;
            return receiver != null && receiver.TryGetSample(playerId, out var sample) && (packet = sample.Packet) != null;
        }

        public void Configure(UdpReceiver source, string id, Color color, int layer, Camera camera)
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
            receiver = source;
            playerId = id;
            viewCamera = camera;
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
            bendAngle = readyBendAngle;
        }

        private void OnDestroy()
        {
            if (receiver != null) receiver.CalibrationRequested -= OnCalibrationRequested;
        }

        private void Update()
        {
            lastUpdateDelta = Mathf.Clamp(Time.deltaTime, 0.005f, 0.08f);
            while (receiver != null && receiver.TryConsumeCast(playerId, out var castPacket))
            {
                latestCastEventId = castPacket.eventId != 0 ? castPacket.eventId : castPacket.clientTimestamp;
                BeginCast();
            }
            UpdateCastAnimation();
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || !receiver.IsFresh(sample) || sample.Packet == null)
            {
                // Do not integrate the orientation gap while the phone is
                // disconnected. The next fresh packet becomes a new motion
                // reference, so reconnecting cannot cause a large jump.
                wasInputFresh = false;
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
                InitializeCalibratedPose();
            }

            // DeviceOrientationToQuaternion maps phone-local vectors to Unity
            // world space. Use the active world-space change from calibration
            // to the current pose; the inverse order would describe the
            // opposite (world-to-phone) transform.
            var relative = deviceRotation * Quaternion.Inverse(baseline);
            if (!wasInputFresh)
            {
                previousRelative = relative;
                lastSequence = sample.Packet.seq;
                lastTimestamp = sample.Packet.clientTimestamp;
                angularVelocity = Vector3.zero;
                wasInputFresh = true;
            }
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
                // Position is derived from the absolute pose relative to the
                // calibration frame. It is deliberately not integrated from
                // frame-to-frame deltas, so a full turn cannot accumulate drift.
                var relativeLocal = Quaternion.Inverse(baseline) * deviceRotation;
                UpdateAdaptiveScreenOffset(relativeLocal);
                latestGestureVector = new Vector2(angularVelocity.x, angularVelocity.y);
                latestMotionSequence = sample.Packet.seq;
                previousRelative = relative;
                lastSequence = sample.Packet.seq;
                lastTimestamp = sample.Packet.clientTimestamp;
            }

            var targetTip = GetTargetWandTipLocal(relative);
            // Use the target ray as the stable forearm reference. Re-solving
            // the wand direction from the newly solved elbow creates a feedback
            // loop in which a horizontal move can unexpectedly tilt the wrist.
            var targetWandDirection = GetWandDirection(relative, (targetTip - shoulderOffset).normalized);
            var targetWrist = targetTip - targetWandDirection * wandLength;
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
            var directionBlend = 1f - Mathf.Exp(-rotationSmoothing * lastUpdateDelta);
            wandDirection = Vector3.Slerp(wandDirection, targetWandDirection, directionBlend).normalized;
            visualSpeed = Mathf.Lerp(visualSpeed, Mathf.Min(angularVelocity.magnitude * 0.32f, 12f), 1f - Mathf.Exp(-10f * lastUpdateDelta));
            UpdateVisuals();
            SetVisualState(true);
        }

        private void BeginCast()
        {
            if (castPhase != CastPhase.Ready) return;
            castPhase = CastPhase.Windup;
            castPhaseTime = 0f;
            visualSpeed = Mathf.Max(visualSpeed, 7.5f);
        }

        private void UpdateCastAnimation()
        {
            switch (castPhase)
            {
                case CastPhase.Ready:
                    bendAngle = readyBendAngle;
                    return;
                case CastPhase.Windup:
                    castPhaseTime += lastUpdateDelta;
                    var windupProgress = Mathf.Clamp01(castPhaseTime / Mathf.Max(0.01f, windupDuration));
                    bendAngle = Mathf.Lerp(readyBendAngle, readyBendAngle + windupExtraAngle, windupProgress * windupProgress);
                    if (windupProgress >= 1f)
                    {
                        castPhase = CastPhase.Strike;
                        castPhaseTime = 0f;
                    }
                    return;
                case CastPhase.Strike:
                    castPhaseTime += lastUpdateDelta;
                    var strikeProgress = Mathf.Clamp01(castPhaseTime / Mathf.Max(0.01f, strikeDuration));
                    var strikeEase = 1f - Mathf.Pow(1f - strikeProgress, 3f);
                    bendAngle = Mathf.Lerp(readyBendAngle + windupExtraAngle, 0f, strikeEase);
                    if (strikeProgress >= 1f)
                    {
                        castPhase = CastPhase.Recover;
                        castPhaseTime = 0f;
                    }
                    return;
                case CastPhase.Recover:
                    castPhaseTime += lastUpdateDelta;
                    var recoverProgress = Mathf.Clamp01(castPhaseTime / Mathf.Max(0.01f, recoverDuration));
                    bendAngle = Mathf.Lerp(0f, readyBendAngle, Mathf.SmoothStep(0f, 1f, recoverProgress));
                    if (recoverProgress >= 1f)
                    {
                        castPhase = CastPhase.Ready;
                        castPhaseTime = 0f;
                        bendAngle = readyBendAngle;
                    }
                    return;
            }
        }

        private Vector3 GetWandDirection(Quaternion relative, Vector3 forearmDirection)
        {
            // Transport the calibrated wrist-bend plane with the complete
            // phone pose. This keeps the physical long-edge direction valid
            // even after the phone is tilted or held horizontally.
            var bendAxisReference = RelativeDirectionToLocal(relative, neutralBendAxis);
            var bendAxis = Vector3.ProjectOnPlane(bendAxisReference, forearmDirection);
            if (bendAxis.sqrMagnitude < 0.0001f && hasBendAxis)
                bendAxis = Vector3.ProjectOnPlane(previousBendAxis, forearmDirection);
            if (bendAxis.sqrMagnitude < 0.0001f)
                bendAxis = Vector3.ProjectOnPlane(
                    RelativeDirectionToLocal(relative, Vector3.right),
                    forearmDirection);
            if (bendAxis.sqrMagnitude < 0.0001f)
                bendAxis = Vector3.Cross(forearmDirection, Vector3.up);
            if (bendAxis.sqrMagnitude < 0.0001f)
                bendAxis = Vector3.right;
            bendAxis.Normalize();
            // Keep the bend plane continuous when the transported axis gets
            // close to the forearm direction. Without this sign continuity,
            // the two valid IK solutions exchange places and the wrist appears
            // to flip left/right at the top of the movement range.
            if (hasBendAxis && Vector3.Dot(bendAxis, previousBendAxis) < 0f)
                bendAxis = -bendAxis;
            previousBendAxis = bendAxis;
            hasBendAxis = true;
            var positiveCandidate = (Quaternion.AngleAxis(bendAngle, bendAxis) * forearmDirection).normalized;
            var negativeCandidate = (Quaternion.AngleAxis(bendAngle, -bendAxis) * forearmDirection).normalized;
            if (initializingPose)
            {
                wristBranchSign = Vector3.Dot(negativeCandidate, neutralWandDirection) >=
                                   Vector3.Dot(positiveCandidate, neutralWandDirection)
                    ? -1
                    : 1;
            }
            return wristBranchSign < 0 ? negativeCandidate : positiveCandidate;
        }

        public void Calibrate()
        {
            if (receiver == null || !receiver.TryGetSample(playerId, out var sample) || sample.Packet == null) return;
            baseline = DeviceOrientationToQuaternion(sample.Packet);
            previousRelative = Quaternion.identity;
            hasBaseline = true;
            hasPose = false;
            wasInputFresh = false;
            lastSequence = sample.Packet.seq;
            lastTimestamp = sample.Packet.clientTimestamp;
            latestMotionSequence = -1;
            latestCastEventId = -1;
            angularVelocity = Vector3.zero;
            latestGestureVector = Vector2.zero;
            adaptiveScreenOffset = Vector2.zero;
            previousBendAxis = Vector3.right;
            hasBendAxis = false;
            previousElbowPole = elbowPoleDirection.normalized;
            hasElbowPole = false;
            visualSpeed = 0f;
            castPhase = CastPhase.Ready;
            castPhaseTime = 0f;
            bendAngle = readyBendAngle;
            wandDirection = neutralWandDirection;
            wristPosition = GetNeutralWristPosition();
            elbowPosition = shoulderOffset;
            InitializeCalibratedPose();
            wandTrail?.Clear();
        }

        private void InitializeCalibratedPose()
        {
            initializingPose = true;
            hasPose = false;
            var relative = Quaternion.identity;
            var targetTip = GetTargetWandTipLocal(relative);
            var targetWandDirection = GetWandDirection(
                relative,
                (targetTip - shoulderOffset).normalized);
            for (var iteration = 0; iteration < 2; iteration++)
            {
                var trialWrist = targetTip - targetWandDirection * wandLength;
                SolveArmPose(trialWrist, out var trialSolvedWrist, out var trialElbow);
                var trialForearm = (trialSolvedWrist - trialElbow).normalized;
                targetWandDirection = GetWandDirection(relative, trialForearm);
            }

            var targetWrist = targetTip - targetWandDirection * wandLength;
            SolveArmPose(targetWrist, out wristPosition, out elbowPosition);
            var forearmDirection = (wristPosition - elbowPosition).normalized;
            wandDirection = GetWandDirection(relative, forearmDirection);
            hasPose = true;
            initializingPose = false;
        }

        private void OnCalibrationRequested(string requestedPlayerId)
        {
            if (requestedPlayerId == playerId) Calibrate();
        }

        private Vector3 GetTargetWandTipLocal(Quaternion relative)
        {
            if (viewCamera == null || transform.parent == null)
                return GetNeutralWristPosition() + neutralWandDirection * wandLength;

            var input = GetAdaptivePoseInput();
            var viewportX = 0.5f + input.screenOffset.x;
            var viewportY = 0.62f + input.screenOffset.y;
            viewportX = Mathf.Clamp01(viewportX);
            viewportY = Mathf.Clamp01(viewportY);

            var targetWorld = viewCamera.ViewportToWorldPoint(
                new Vector3(viewportX, viewportY, targetTipDepth));
            return transform.parent.InverseTransformPoint(targetWorld);
        }

        private struct AdaptivePoseInput
        {
            public Vector2 screenOffset;
        }

        private AdaptivePoseInput GetAdaptivePoseInput()
        {
            var input = new AdaptivePoseInput();
            input.screenOffset = adaptiveScreenOffset;
            return input;
        }

        private void UpdateAdaptiveScreenOffset(Quaternion relativeLocal)
        {
            // The rotation vector is expressed in the calibration phone frame:
            // X = short edge, Y = long edge, Z = screen normal. Only X/Z
            // affect the screen position; long-edge rotation belongs to the
            // wrist bend and must not accumulate position drift.
            var rotationVector = QuaternionToRotationVector(relativeLocal) * Mathf.Rad2Deg;
            var shortAngle = ApplyAngleDeadZone(-rotationVector.x);
            var normalAngle = ApplyAngleDeadZone(rotationVector.z);
            var horizontalRatio = Mathf.Clamp(shortAngle / Mathf.Max(0.01f, horizontalAimAngle), -1f, 1f);
            var verticalRatio = Mathf.Clamp(normalAngle / Mathf.Max(0.01f, verticalAimAngle), -1f, 1f);
            adaptiveScreenOffset = new Vector2(
                horizontalRatio * horizontalScreenInset,
                verticalRatio * (verticalRatio >= 0f ? upperScreenInset : lowerScreenInset));
        }

        private static float ApplyAngleDeadZone(float angle)
        {
            const float deadZoneDegrees = 0.35f;
            return Mathf.Abs(angle) <= deadZoneDegrees ? 0f : angle;
        }

        private Vector3 RelativeDirectionToLocal(Quaternion relative, Vector3 calibrationLocalDirection)
        {
            var worldDirection = transform.parent != null
                ? transform.parent.TransformDirection(calibrationLocalDirection)
                : calibrationLocalDirection;
            worldDirection = relative * worldDirection;
            return transform.parent != null
                ? transform.parent.InverseTransformDirection(worldDirection).normalized
                : worldDirection.normalized;
        }

        private static Vector3 QuaternionToRotationVector(Quaternion rotation)
        {
            if (rotation.w < 0f)
                rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
            rotation.ToAngleAxis(out var angle, out var axis);
            if (angle > 180f)
            {
                angle = 360f - angle;
                axis = -axis;
            }
            if (axis.sqrMagnitude < 0.0001f || angle < 0.0001f)
                return Vector3.zero;
            return axis.normalized * (angle * Mathf.Deg2Rad);
        }

        private void SolveArm(Vector3 targetWrist, out Vector3 targetElbow)
        {
            SolveArmPose(targetWrist, out var solvedWrist, out targetElbow);
            wristPosition = solvedWrist;
        }

        private void SolveArmPose(Vector3 targetWrist, out Vector3 solvedWrist, out Vector3 targetElbow)
        {
            var shoulder = shoulderOffset;
            var toWrist = targetWrist - shoulder;
            var distance = Mathf.Clamp(toWrist.magnitude, Mathf.Abs(upperArmLength - forearmLength) + 0.02f, upperArmLength + forearmLength - 0.02f);
            var axis = toWrist.sqrMagnitude > 0.0001f ? toWrist.normalized : Vector3.forward;
            solvedWrist = shoulder + axis * distance;
            var pole = Vector3.ProjectOnPlane(elbowPoleDirection, axis);
            if (pole.sqrMagnitude < 0.0001f && hasElbowPole)
                pole = Vector3.ProjectOnPlane(previousElbowPole, axis);
            if (pole.sqrMagnitude < 0.0001f && hasPose)
                pole = Vector3.ProjectOnPlane(elbowPosition - shoulder, axis);
            if (pole.sqrMagnitude < 0.0001f)
                pole = Vector3.Cross(axis, Vector3.up);
            if (pole.sqrMagnitude < 0.0001f)
                pole = Vector3.ProjectOnPlane(Vector3.right, axis);
            if (pole.sqrMagnitude < 0.0001f)
                pole = Vector3.forward;
            pole.Normalize();
            if (hasElbowPole && Vector3.Dot(pole, previousElbowPole) < 0f)
                pole = -pole;
            previousElbowPole = pole;
            hasElbowPole = true;
            var along = (upperArmLength * upperArmLength + distance * distance - forearmLength * forearmLength) / (2f * distance);
            var height = Mathf.Sqrt(Mathf.Max(0f, upperArmLength * upperArmLength - along * along));
            // Always use the configured right-arm pole branch. The previous
            // elbow is used only above when the pole projection degenerates,
            // so a transient bad frame can recover on the next valid frame.
            targetElbow = shoulder + axis * along + pole * height;
        }

        private Vector3 GetNeutralWristPosition()
        {
            var basePosition = shoulderOffset + neutralForearmDirection.normalized * wristReach;
            return new Vector3(basePosition.x, basePosition.y, targetTipDepth);
        }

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
            wandTip = tip.transform;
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
