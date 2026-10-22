using System;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using Unity.Collections;

namespace MusicGame.ARController
{
    /// <summary>ARCore controller. Network setup is independent of AR tracking.</summary>
    public sealed class ArControllerApp : MonoBehaviour
    {
        [Header("LAN (manual fallback)")]
        [SerializeField] private string gatewayHost = "";
        [SerializeField] private int gatewayPort = 5006;
        [SerializeField] private string roomId = "";
        [Header("Pose")]
        [SerializeField, Min(1f)] private float sendRate = 60f;
        [SerializeField] private Vector3 gripOffset = new Vector3(0f, -0.06f, 0.12f);
        [Header("Stability")]
        [SerializeField, Min(0f)] private float stationaryPositionStepThreshold = 0.0005f;
        [SerializeField, Min(0f)] private float stationaryRotationStepThreshold = 0.08f;
        [SerializeField, Min(0f)] private float stationaryHoldDelay = 0.35f;
        [Header("Camera")]
        [SerializeField, Min(1)] private int targetCameraWidth = 1280;
        [SerializeField, Min(1)] private int targetCameraHeight = 720;
        [Header("Short inertial bridge")]
        [SerializeField, Range(0f, 0.35f)] private float inertialBridgeDuration = 0.18f;
        [SerializeField, Min(0.1f)] private float inertialMaxLinearSpeed = 4f;
        [SerializeField, Min(30f)] private float inertialMaxAngularSpeed = 720f;

        private ARSession session;
        private ARInputManager arInputManager;
        private Camera arCamera;
        private LanGatewayClient network;
        private Quaternion calibrationRotation = Quaternion.identity;
        private Vector3 calibrationPosition;
        private bool calibrated;
        private bool showManual;
        private long sequence;
        private int calibrationId;
        private float nextSendTime;
        private float fpsWindowStart;
        private int fpsFrameCount;
        private int sentInWindow;
        private float appFps;
        private float sendFps;
        private string calibrationStatus = "Hold the phone in your starting grip, then calibrate.";
        private string portText = "5006";
        private Vector2 roomScroll;
        private InputAction cameraPositionAction;
        private InputAction cameraRotationAction;
        private TrackedPoseDriver cameraPoseDriver;
        private Vector3 lastSentPosition;
        private Quaternion lastSentRotation = Quaternion.identity;
        private float nextInputManagerRetry;
        private ARCameraManager cameraManager;
        private ARCameraBackground cameraBackground;
        private Vector3 calibrationCameraPosition;
        private int acknowledgedCalibrationId;
        private float nextCalibrationRetry;
        private int trackingRevision;
        private bool trackingUsable;
        private float trackingStableSince = -1f;
        private float lastCameraFrameTime = -10f;
        private long lastCameraTimestamp = -1;
        private int cameraFramesInWindow;
        private float cameraFps;
        private int configurationAttempts;
        private float nextConfigurationAttempt = 1f;
        private string cameraConfiguration = "Waiting for camera configuration";
        private string diagnostics = "";
        private float nextDiagnosticsTime;
        private bool previewVisible = true;
        private Vector3 lastRawPosePosition;
        private Quaternion lastRawPoseRotation = Quaternion.identity;
        private bool hasRawPose;
        private float stillSince = -1f;
        private bool hasInertialPose;
        private Vector3 inertialPosition;
        private Quaternion inertialRotation = Quaternion.identity;
        private Vector3 inertialLinearVelocity;
        private Vector3 inertialAngularVelocity;
        private float lastValidPoseTime = -1f;
        private float lastValidPoseSampleTime = -1f;

        private bool PoseInputsReady => cameraPositionAction != null && cameraRotationAction != null &&
            cameraPositionAction.enabled && cameraRotationAction.enabled &&
            cameraPositionAction.controls.Count > 0 && cameraRotationAction.controls.Count > 0;
        private bool InputSubsystemRunning => arInputManager != null && arInputManager.subsystem != null && arInputManager.subsystem.running;
        private bool CanReadPose => ARSession.state == ARSessionState.SessionTracking && InputSubsystemRunning && PoseInputsReady;

        [Serializable] private sealed class PoseMessage
        {
            public string type = "ar-pose";
            public string roomId;
            public string playerId;
            public string sessionId;
            public long seq;
            public long clientTimestamp;
            public PosePosition posePosition;
            public PoseRotation poseRotation;
            public string trackingState;
            public int calibrationId;
            public double sampleTime;
            public int trackingRevision;
            public string notTrackingReason;
            public PosePosition rawCameraPosition;
            public PoseRotation rawCameraRotation;
            public PosePosition cameraDisplacement;
            public float phoneFps;
            public float cameraFps;
            public float sendFps;
        }
        [Serializable] private sealed class PosePosition { public float x; public float y; public float z; }
        [Serializable] private sealed class PoseRotation { public float x; public float y; public float z; public float w; }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            CreateArSessionIfNeeded();
            network = new LanGatewayClient();
            network.Connected += OnConnected;
            network.Disconnected += () => calibrated = false;
            network.CalibrationAcknowledged += id =>
            {
                if (id != calibrationId) return;
                acknowledgedCalibrationId = id;
                calibrationStatus = "Calibrated / gateway acknowledged (PC receives pose separately)";
            };
            portText = gatewayPort.ToString();
            network.StartDiscovery(gatewayPort);
        }

        private void OnConnected()
        {
            // A reconnected gateway may have assigned a different player slot.
            calibrated = false;
            acknowledgedCalibrationId = -1;
            hasRawPose = false;
            stillSince = -1f;
            calibrationStatus = "Connected. Hold your starting grip and calibrate.";
            hasInertialPose = false;
            lastValidPoseTime = -1f;
        }

        private void OnDestroy()
        {
            network?.Dispose();
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrame;
            // Unbind callbacks before disposing the actions owned by this app.
            if (cameraPoseDriver != null) cameraPoseDriver.enabled = false;
            cameraPositionAction?.Dispose();
            cameraRotationAction?.Dispose();
        }
        private void Update()
        {
            network?.Tick();
            fpsFrameCount++;
            if (fpsWindowStart <= 0f) fpsWindowStart = Time.unscaledTime;
            if (Time.unscaledTime - fpsWindowStart >= 1f)
            {
                var elapsed = Time.unscaledTime - fpsWindowStart;
                appFps = fpsFrameCount / elapsed;
                sendFps = sentInWindow / elapsed;
                cameraFps = cameraFramesInWindow / elapsed;
                fpsWindowStart = Time.unscaledTime;
                fpsFrameCount = 0;
                sentInWindow = 0;
                cameraFramesInWindow = 0;
            }
            TryConfigureCamera();
            if (network.Joined && calibrated && acknowledgedCalibrationId != calibrationId &&
                Time.unscaledTime >= nextCalibrationRetry)
            {
                nextCalibrationRetry = Time.unscaledTime + 0.35f;
                network.SendControl("calibrate", calibrationId);
            }
            // ARInputManager discovers the loader only in OnEnable. Retry once
            // XR initialization finishes if this runtime-created object was early.
            if (arInputManager != null && arInputManager.subsystem == null && Time.unscaledTime >= nextInputManagerRetry)
            {
                nextInputManagerRetry = Time.unscaledTime + 1f;
                var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
                if (loader != null && loader.GetLoadedSubsystem<XRInputSubsystem>() != null)
                {
                    arInputManager.enabled = false;
                    arInputManager.enabled = true;
                }
            }
        }

        private void LateUpdate()
        {
            // Sample after the Input System / pose driver have updated the camera.
            if (arCamera == null || session == null || network == null) return;
            var now = Time.unscaledTime;
            var valid = CanReadPose && now - lastCameraFrameTime < 0.6f;
            if (!valid) trackingStableSince = -1f;
            else if (trackingStableSince < 0f) trackingStableSince = now;
            // Do not immediately consume unstable poses after relocalization.
            var usable = valid && now - trackingStableSince >= 0.35f;
            if (usable != trackingUsable)
            {
                trackingUsable = usable;
                trackingRevision++;
                hasRawPose = false;
                stillSince = usable ? now : -1f;
                nextSendTime = now;
            }
            if (now >= nextDiagnosticsTime)
            {
                nextDiagnosticsTime = now + 0.2f;
                diagnostics = $"Pose controls: {cameraPositionAction?.controls.Count ?? 0}/{cameraRotationAction?.controls.Count ?? 0}  XR input: {(InputSubsystemRunning ? "running" : "not running")}\n" +
                    $"Camera (m): {arCamera.transform.position.ToString("F3")}\n" +
                    $"Camera delta (m): {(Quaternion.Inverse(calibrationRotation) * (arCamera.transform.position - calibrationCameraPosition)).ToString("F3")}\n" +
                    $"Sent #{sequence}  grip delta (m): {lastSentPosition.ToString("F3")}  rotation: {Quaternion.Angle(Quaternion.identity, lastSentRotation):F1} deg\n" +
                    $"App: {appFps:F1} FPS  Camera: {cameraFps:F1} FPS  Send: {sendFps:F1} Hz\n" +
                    $"{cameraConfiguration}\nPose: {(trackingUsable ? "ready" : "paused / recovering")}  Reason: {ARSession.notTrackingReason}";
            }
            if (!network.Joined || !calibrated || now < nextSendTime) return;
            // Send explicit paused status too, instead of leaving a stale valid pose.
            var bridgeActive = !trackingUsable && calibrated && hasInertialPose &&
                now - lastValidPoseTime <= inertialBridgeDuration;
            var sendInterval = 1f / ((trackingUsable || bridgeActive) ? Mathf.Max(1f, sendRate) : 10f);
            nextSendTime = Mathf.Max(nextSendTime + sendInterval, now);
            SendPose();
            sentInWindow++;
        }

        private void OnGUI()
        {
            if (network == null) return;
            // Logical UI coordinates keep touch targets usable on high-DPI phones.
            var previousMatrix = GUI.matrix;
            var scale = Mathf.Max(0.1f, Mathf.Min(Screen.width / 600f, Screen.height / 940f));
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect(16, 16, 568, 908), GUI.skin.box);
            GUILayout.Label("ARCore Motion Controller");
            GUILayout.Label(network.Status);
            GUILayout.Label($"Tracking: {ARSession.state}");
            GUILayout.Label($"Gateway: {network.GatewayAddress}  Room: {network.RoomId}  Player: {network.PlayerId}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Search again", GUILayout.Height(48))) network.StartDiscovery(gatewayPort);
            GUI.enabled = network.Joined && trackingUsable;
            if (GUILayout.Button("Calibrate / Recenter", GUILayout.Height(48))) Calibrate();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(calibrationStatus);
            if (!PoseInputsReady) GUILayout.Label("Waiting for AR pose input bindings (camera preview alone is not 6DoF tracking).");
            GUILayout.Label(diagnostics);
            var showPreview = GUILayout.Toggle(previewVisible, "Camera preview (tracking stays active when hidden)");
            if (showPreview != previewVisible)
            {
                previewVisible = showPreview;
                if (cameraBackground != null) cameraBackground.enabled = previewVisible;
            }
            GUILayout.Label("Connect phone and PC to the same Wi-Fi / hotspot.\nOne available room joins automatically; P1/P2 is assigned by the PC.");

            if (network.NeedsSelection)
            {
                roomScroll = GUILayout.BeginScrollView(roomScroll, GUILayout.Height(175));
                foreach (var candidate in network.Candidates)
                {
                    GUI.enabled = !candidate.Full;
                    if (GUILayout.Button($"{candidate.Name}  {candidate.Endpoint.Address}\nRoom {candidate.RoomId}" + (candidate.Full ? " (FULL)" : ""), GUILayout.Height(50))) network.Select(candidate);
                }
                GUI.enabled = true;
                GUILayout.EndScrollView();
            }

            showManual = GUILayout.Toggle(showManual, "Manual fallback (if LAN broadcast is blocked)", GUILayout.Height(38));
            if (showManual)
            {
                GUILayout.Label("PC IPv4 address (no http://)");
                gatewayHost = GUILayout.TextField(gatewayHost, GUILayout.Height(34));
                GUILayout.BeginHorizontal();
                GUILayout.Label("UDP port");
                portText = GUILayout.TextField(portText, GUILayout.Height(34));
                GUILayout.Label("Room (optional)");
                roomId = GUILayout.TextField(roomId, GUILayout.Height(34));
                GUILayout.EndHorizontal();
                if (GUILayout.Button("Connect to this PC", GUILayout.Height(44)))
                {
                    if (int.TryParse(portText, out var port) && port > 0 && port <= 65535 && !string.IsNullOrWhiteSpace(gatewayHost)) network.ConnectManual(gatewayHost, port, roomId);
                    else calibrationStatus = "Enter a PC IPv4 address and a UDP port from 1 to 65535.";
                }
            }
            GUILayout.EndArea();
            GUI.matrix = previousMatrix;
        }

        private void CreateArSessionIfNeeded()
        {
            var sessionObject = new GameObject("AR Session");
            session = sessionObject.AddComponent<ARSession>();
            // Do not block Unity's render loop on the camera's native cadence.
            // ARCore frames are still consumed when available, while the UI and
            // network sender can run at the requested application rate.
            session.matchFrameRateRequested = false;
            // ARSession manages tracking/camera, not device pose input. Unity's
            // standard AR Session includes this component to start ARCore-Input.
            arInputManager = sessionObject.AddComponent<ARInputManager>();
            var originObject = new GameObject("XR Origin");
            var origin = originObject.AddComponent<XROrigin>();
            var cameraObject = new GameObject("AR Camera");
            cameraObject.transform.SetParent(originObject.transform, false);
            arCamera = cameraObject.AddComponent<Camera>();
            cameraManager = cameraObject.AddComponent<ARCameraManager>();
            cameraManager.frameReceived += OnCameraFrame;
            cameraBackground = cameraObject.AddComponent<ARCameraBackground>();
            origin.Camera = arCamera;
            // ARCameraManager provides camera frames; it does not move the Transform.
            cameraPoseDriver = cameraObject.AddComponent<TrackedPoseDriver>();
            cameraPoseDriver.enabled = false;
            cameraPositionAction = new InputAction("AR Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            cameraPositionAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            cameraRotationAction = new InputAction("AR Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            cameraRotationAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            cameraPoseDriver.positionInput = new InputActionProperty(cameraPositionAction);
            cameraPoseDriver.rotationInput = new InputActionProperty(cameraRotationAction);
            // Like AR Foundation's generated XR Origin, leave trackingStateInput
            // unbound: HandheldARInputDevice is not an XRHMD. The app separately
            // gates calibration and transmission on ARSession.SessionTracking.
            cameraPoseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            cameraPoseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            cameraPoseDriver.enabled = true;
        }

        private void Calibrate()
        {
            if (arCamera == null || !network.Joined || !trackingUsable) return;
            calibrationPosition = GetGripPosition();
            calibrationCameraPosition = arCamera.transform.position;
            calibrationRotation = arCamera.transform.rotation;
            calibrated = true;
            calibrationId++;
            hasRawPose = false;
            hasInertialPose = false;
            inertialLinearVelocity = Vector3.zero;
            inertialAngularVelocity = Vector3.zero;
            lastValidPoseTime = -1f;
            lastValidPoseSampleTime = -1f;
            stillSince = Time.unscaledTime;
            nextSendTime = Time.unscaledTime;
            nextCalibrationRetry = Time.unscaledTime + 0.35f;
            lastSentPosition = Vector3.zero;
            lastSentRotation = Quaternion.identity;
            // Never restart the sequence on recenter: the PC rejects older packets.
            network.SendControl("calibrate", calibrationId);
            calibrationStatus = "Calibrated / sending pose; waiting for gateway acknowledgment";
        }

        private Vector3 GetGripPosition() => arCamera.transform.position + arCamera.transform.rotation * gripOffset;
        private void SendPose()
        {
            var bridgeActive = !trackingUsable && calibrated && hasInertialPose &&
                Time.unscaledTime - lastValidPoseTime <= inertialBridgeDuration;
            var rawP = trackingUsable ? Quaternion.Inverse(calibrationRotation) * (GetGripPosition() - calibrationPosition) : lastSentPosition;
            var rawQ = trackingUsable ? Quaternion.Inverse(calibrationRotation) * arCamera.transform.rotation : lastSentRotation;
            var p = rawP;
            var q = rawQ;
            if (trackingUsable)
            {
                var positionStep = hasRawPose ? Vector3.Distance(rawP, lastRawPosePosition) : 0f;
                var rotationStep = hasRawPose ? Quaternion.Angle(lastRawPoseRotation, rawQ) : 0f;
                var nearlyStill = hasRawPose && positionStep <= stationaryPositionStepThreshold &&
                    rotationStep <= stationaryRotationStepThreshold;
                if (nearlyStill)
                {
                    if (stillSince < 0f) stillSince = Time.unscaledTime;
                }
                else stillSince = -1f;
                // Once the device has been still for a short period, ignore
                // sub-pixel ARCore pose drift until a deliberate movement is
                // detected. This is a deadband, not an automatic recenter.
                if (stillSince >= 0f && Time.unscaledTime - stillSince >= stationaryHoldDelay)
                {
                    p = lastSentPosition;
                    q = lastSentRotation;
                }
                lastRawPosePosition = rawP;
                lastRawPoseRotation = rawQ;
                hasRawPose = true;
                var sampleNow = Time.realtimeSinceStartup;
                var sampleDelta = sampleNow - lastValidPoseSampleTime;
                if (hasInertialPose && sampleDelta > 0.003f && sampleDelta < 0.25f)
                {
                    inertialLinearVelocity = Vector3.ClampMagnitude((p - inertialPosition) / sampleDelta, inertialMaxLinearSpeed);
                    var deltaRotation = q * Quaternion.Inverse(inertialRotation);
                    deltaRotation.ToAngleAxis(out var angle, out var axis);
                    if (angle > 180f) angle -= 360f;
                    if (axis.sqrMagnitude < 0.0001f || Mathf.Abs(angle) < 0.001f)
                        inertialAngularVelocity = Vector3.zero;
                    else
                        inertialAngularVelocity = Vector3.ClampMagnitude(axis.normalized * (angle / sampleDelta), inertialMaxAngularSpeed);
                }
                inertialPosition = p;
                inertialRotation = q;
                hasInertialPose = true;
                lastValidPoseSampleTime = sampleNow;
                lastValidPoseTime = Time.unscaledTime;
            }
            else if (bridgeActive)
            {
                var elapsed = Mathf.Clamp(Time.unscaledTime - lastValidPoseTime, 0f, inertialBridgeDuration);
                p = inertialPosition + inertialLinearVelocity * elapsed;
                var angularSpeed = inertialAngularVelocity.magnitude;
                q = angularSpeed > 0.001f
                    ? Quaternion.AngleAxis(angularSpeed * elapsed, inertialAngularVelocity / angularSpeed) * inertialRotation
                    : inertialRotation;
            }
            var cameraDelta = Quaternion.Inverse(calibrationRotation) * (arCamera.transform.position - calibrationCameraPosition);
            lastSentPosition = p;
            lastSentRotation = q;
            network.Send(new PoseMessage
            {
                roomId = network.RoomId, playerId = network.PlayerId, sessionId = network.SessionId,
                calibrationId = calibrationId, seq = ++sequence, clientTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                sampleTime = Time.realtimeSinceStartupAsDouble,
                trackingRevision = trackingRevision,
                notTrackingReason = ARSession.notTrackingReason.ToString(),
                rawCameraPosition = new PosePosition { x = arCamera.transform.localPosition.x, y = arCamera.transform.localPosition.y, z = arCamera.transform.localPosition.z },
                rawCameraRotation = new PoseRotation { x = arCamera.transform.localRotation.x, y = arCamera.transform.localRotation.y, z = arCamera.transform.localRotation.z, w = arCamera.transform.localRotation.w },
                cameraDisplacement = new PosePosition { x = cameraDelta.x, y = cameraDelta.y, z = cameraDelta.z },
                phoneFps = appFps, cameraFps = cameraFps, sendFps = sendFps,
                posePosition = new PosePosition { x = p.x, y = p.y, z = p.z },
                poseRotation = new PoseRotation { x = q.x, y = q.y, z = q.z, w = q.w },
                trackingState = trackingUsable ? "SessionTracking" : (bridgeActive ? "InertialBridge" : "Paused")
            });
        }

        private void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (args.timestampNs.HasValue && args.timestampNs.Value == lastCameraTimestamp) return;
            lastCameraTimestamp = args.timestampNs ?? lastCameraTimestamp;
            lastCameraFrameTime = Time.unscaledTime;
            cameraFramesInWindow++;
        }

        private void TryConfigureCamera()
        {
            if (calibrated || configurationAttempts >= 3 || cameraManager == null ||
                cameraManager.subsystem == null || !cameraManager.subsystem.running ||
                Time.unscaledTime < nextConfigurationAttempt) return;
            nextConfigurationAttempt = Time.unscaledTime + 2f;
            configurationAttempts++;
            try
            {
                using (var configurations = cameraManager.GetConfigurations(Allocator.Temp))
                {
                    if (configurations.Length == 0) return;
                    var best = 0;
                    var bestScore = double.MaxValue;
                    var targetArea = (double)targetCameraWidth * targetCameraHeight;
                    var targetAspect = (double)targetCameraWidth / targetCameraHeight;
                    for (var i = 0; i < configurations.Length; i++)
                    {
                        var c = configurations[i];
                        var frameRate = c.framerate ?? 30;
                        var area = (double)c.width * c.height;
                        var aspect = (double)c.width / Math.Max(1, c.height);
                        // Prefer 60 Hz, then a medium resolution close to
                        // 1280x720. This avoids both low-detail 640x480 and
                        // unnecessarily expensive 4K configurations.
                        var framePenalty = frameRate >= 60 ? 0d : 1e9d + (60 - frameRate) * 1e6d;
                        var areaPenalty = Math.Abs(Math.Log(Math.Max(1d, area) / targetArea));
                        var aspectPenalty = Math.Abs(aspect - targetAspect) * 0.25d;
                        var score = framePenalty + areaPenalty + aspectPenalty;
                        if (score < bestScore) { best = i; bestScore = score; }
                    }
                    var selected = configurations[best];
                    cameraManager.currentConfiguration = selected;
                    cameraConfiguration = $"Camera config: {selected.width}x{selected.height} @ {selected.framerate ?? 0} Hz (supported)";
                    configurationAttempts = 3;
                }
            }
            catch (Exception error)
            {
                cameraConfiguration = "Default camera config: " + error.GetType().Name;
            }
        }
    }
}
