using UnityEngine;
using UnityEngine.InputSystem;

namespace MusicGame.MotionDemo
{
    /// <summary>Attach to an empty GameObject in an empty 3D scene to create the demo.</summary>
    public sealed class MotionDemoBootstrap : MonoBehaviour
    {
        [Header("First-person split-screen")]
        [SerializeField, Min(2.5f)] private float positionHemisphereRadius = 4.35f;
        [SerializeField, Range(45f, 100f)] private float fieldOfView = 75f;
        [SerializeField, Min(0.1f)] private float cylinderHalfLength = 0.42f;
        [Header("Expressive translation response")]
        [SerializeField, Min(0f)] private float accelerationSensitivity = 5f;
        [SerializeField, Min(0f)] private float velocityDamping = 2.8f;
        private const int PlayerOneLayer = 30;
        private const int PlayerTwoLayer = 31;
        private UdpReceiver receiver;
        private CylinderMotionController playerOne;
        private CylinderMotionController playerTwo;

        private void Start()
        {
            receiver = gameObject.GetComponent<UdpReceiver>() ?? gameObject.AddComponent<UdpReceiver>();
            // The generated demo owns the view while running. A scene's old camera
            // must not paint over the two viewports (no scene assets are modified).
            foreach (var oldCamera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                oldCamera.enabled = false;
            CreateLight();
            playerOne = CreatePlayer("P1", new Vector3(-2.6f, 1.25f, 0f), new Color(0.18f, 0.55f, 1f), PlayerOneLayer, new Rect(0f, 0f, 0.5f, 1f));
            playerTwo = CreatePlayer("P2", new Vector3(2.6f, 1.25f, 0f), new Color(1f, 0.32f, 0.2f), PlayerTwoLayer, new Rect(0.5f, 0f, 0.5f, 1f));
        }

        private CylinderMotionController CreatePlayer(string playerId, Vector3 position, Color guideColor, int layer, Rect viewport)
        {
            var root = new GameObject($"{playerId} View Origin");
            root.transform.SetParent(transform, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.identity;
            root.layer = layer;
            root.AddComponent<SphereGuide>().Configure(positionHemisphereRadius, guideColor);
            CreateCamera(root.transform, playerId, viewport, layer);

            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = $"{playerId} Cylinder (phone top = upper cap)";
            cylinder.transform.SetParent(root.transform, false);
            cylinder.layer = layer;
            cylinder.transform.localScale = new Vector3(0.18f, cylinderHalfLength, 0.18f);
            var renderer = cylinder.GetComponent<Renderer>();
            // A dedicated material prevents either player from recoloring the other
            // and allows the headless edit-mode checks without implicit material clones.
            renderer.sharedMaterial = new Material(renderer.sharedMaterial) { color = guideColor };

            var tip = new GameObject("Tip Trail");
            tip.transform.SetParent(cylinder.transform, false);
            tip.layer = layer;
            tip.transform.localPosition = Vector3.up;
            var trail = tip.AddComponent<TrailRenderer>();
            trail.time = 0.15f;
            trail.startWidth = 0.11f;
            trail.endWidth = 0.01f;
            trail.material = new Material(Shader.Find("Sprites/Default"));
            trail.startColor = guideColor;
            trail.endColor = new Color(guideColor.r, guideColor.g, guideColor.b, 0f);

            var controller = cylinder.AddComponent<CylinderMotionController>();
            controller.Configure(receiver, playerId, cylinderHalfLength, renderer, trail);
            controller.SetPositionHemisphereRadius(positionHemisphereRadius);
            controller.SetViewPositionOffset(new Vector3(0f, -0.38f, 0.925f) * positionHemisphereRadius);
            controller.SetPositionResponse(accelerationSensitivity, velocityDamping);
            return controller;
        }

        private void CreateCamera(Transform root, string playerId, Rect viewport, int layer)
        {
            var cameraObject = new GameObject($"{playerId} First Person Camera");
            cameraObject.transform.SetParent(root, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.rect = viewport;
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.depth = playerId == "P1" ? 0f : 1f;
            // All generated renderers inherit their player's layer, including guides.
            // No layer names/settings are changed and the other player's wand is hidden.
            camera.cullingMask = 1 << layer;
            camera.backgroundColor = playerId == "P1" ? new Color(0.018f, 0.035f, 0.09f) : new Color(0.09f, 0.028f, 0.045f);
            if (playerId == "P1")
            {
                cameraObject.tag = "MainCamera";
                if (FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length == 0)
                    cameraObject.AddComponent<AudioListener>();
            }
        }

        private static void CreateLight()
        {
            var lightObject = new GameObject("Key Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }

        private void Update()
        {
            if (Keyboard.current?.cKey.wasPressedThisFrame == true) playerOne?.Calibrate();
            if (Keyboard.current?.vKey.wasPressedThisFrame == true) playerTwo?.Calibrate();
        }

        private void OnGUI()
        {
            var oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Screen.width / 1280f, Screen.height / 720f, 1f));
            GUI.Box(new Rect(638, 0, 4, 720), GUIContent.none);
            DrawPlayerPanel(14, playerOne, "P1 - FIRST PERSON", "C");
            DrawPlayerPanel(654, playerTwo, "P2 - FIRST PERSON", "V");
            GUI.Label(new Rect(28, 690, 1220, 24), "Move phone sideways/up/down to translate; tilt to rotate. Phone calibration resets both. Not real-world 6DoF tracking.");
            GUI.matrix = oldMatrix;
        }

        private void DrawPlayerPanel(float x, CylinderMotionController controller, string label, string key)
        {
            GUI.Box(new Rect(x, 14, 612, 156), label);
            var room = string.IsNullOrEmpty(receiver?.ActiveRoomId) ? "waiting" : receiver.ActiveRoomId;
            GUI.Label(new Rect(x + 12, 38, 585, 22), $"Room: {room}   |   Calibrate: {key} / phone button   |   Reach: {positionHemisphereRadius:F1}");
            DrawPlayerDebug(x + 12, 60, controller, label.Substring(0, 2));
        }

        private static void DrawPlayerDebug(float x, float y, CylinderMotionController controller, string label)
        {
            if (controller == null || !controller.TryGetLatestPacket(out var packet))
            {
                GUI.Label(new Rect(x, y, 490, 22), $"{label}: waiting for UDP motion data");
                return;
            }
            GUI.Label(new Rect(x, y, 490, 22), $"{label}: {(controller.IsConnected ? "connected" : "stale")}  speed {controller.Speed:F2}  angle {packet.alpha:F0}/{packet.beta:F0}/{packet.gamma:F0}");
            GUI.Label(new Rect(x, y + 22, 490, 22), $"    tip direction {controller.CurrentDirection.x:F2}, {controller.CurrentDirection.y:F2}, {controller.CurrentDirection.z:F2}");
            GUI.Label(new Rect(x, y + 44, 585, 22), $"    origin {controller.VirtualOriginPosition.x:F2}, {controller.VirtualOriginPosition.y:F2}, {controller.VirtualOriginPosition.z:F2}   displacement {controller.VirtualDisplacement.magnitude:F2}");
            GUI.Label(new Rect(x, y + 66, 585, 22), $"    velocity {controller.VirtualVelocity.magnitude:F2}   accel {controller.LatestLinearAcceleration.magnitude:F2} {(controller.HasLinearAcceleration ? "m/s²" : "unavailable - orientation only")}");
        }
    }
}
