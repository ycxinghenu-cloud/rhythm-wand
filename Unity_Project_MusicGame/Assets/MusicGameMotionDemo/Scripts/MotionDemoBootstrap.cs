using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MusicGame.MotionDemo
{
    /// <summary>Attach to an empty GameObject in an empty 3D scene to create the demo.</summary>
    public sealed class MotionDemoBootstrap : MonoBehaviour
    {
        [Header("First-person split-screen")]
        [SerializeField, Min(2.5f)] private float positionHemisphereRadius = 4.35f;
        [SerializeField, Range(45f, 100f)] private float fieldOfView = 75f;
        [SerializeField, Min(0.1f)] private float cylinderHalfLength = 0.42f;
        [Header("Experimental systems")]
        [SerializeField] private bool enableDirectionHud = false;
        [SerializeField] private bool enableShrinkingNotes = true;
        [Header("Expressive translation response")]
        [SerializeField, Min(0f)] private float accelerationSensitivity = 5f;
        [SerializeField, Min(0f)] private float velocityDamping = 2.8f;
        private const int PlayerOneLayer = 30;
        private const int PlayerTwoLayer = 31;
        private UdpReceiver receiver;
        private IMotionGestureSource playerOne;
        private IMotionGestureSource playerTwo;
        private Camera playerOneCamera;
        private Camera playerTwoCamera;
        private Notes.ShrinkingNoteGame noteGame;

        private void Start()
        {
            receiver = gameObject.GetComponent<UdpReceiver>() ?? gameObject.AddComponent<UdpReceiver>();
            // The generated demo owns the view while running. A scene's old camera
            // must not paint over the two viewports (no scene assets are modified).
            foreach (var oldCamera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                oldCamera.enabled = false;
            CreateLight();
            playerOne = CreatePlayer("P1", new Vector3(-2.6f, 1.25f, 0f), new Color(0.18f, 0.55f, 1f), PlayerOneLayer, new Rect(0f, 0f, 0.5f, 1f), out playerOneCamera);
            playerTwo = CreatePlayer("P2", new Vector3(2.6f, 1.25f, 0f), new Color(1f, 0.32f, 0.2f), PlayerTwoLayer, new Rect(0.5f, 0f, 0.5f, 1f), out playerTwoCamera);
            if (enableShrinkingNotes && Application.isPlaying)
            {
                noteGame = gameObject.AddComponent<Notes.ShrinkingNoteGame>();
                noteGame.Configure(playerOne, playerOneCamera, playerTwo, playerTwoCamera);
            }
            else if (enableDirectionHud) CreateDirectionHud();
        }

        private IMotionGestureSource CreatePlayer(string playerId, Vector3 position, Color guideColor, int layer, Rect viewport, out Camera playerCamera)
        {
            var root = new GameObject($"{playerId} View Origin");
            root.transform.SetParent(transform, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.identity;
            root.layer = layer;
            root.AddComponent<SphereGuide>().Configure(positionHemisphereRadius, guideColor);
            playerCamera = CreateCamera(root.transform, playerId, viewport, layer);

            var arm = new GameObject($"{playerId} Right Arm");
            arm.transform.SetParent(root.transform, false);
            arm.layer = layer;
            var controller = arm.AddComponent<BrowserWandController>();
            controller.Configure(receiver, playerId, guideColor, layer, playerCamera);
            return controller;
        }

        private Camera CreateCamera(Transform root, string playerId, Rect viewport, int layer)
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
            return camera;
        }

        private static void CreateLight()
        {
            var lightObject = new GameObject("Key Light");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
        }

        private void CreateDirectionHud()
        {
            var canvasObject = new GameObject("Direction Note HUD");
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            var solidSprite = CreateSolidSprite();
            // Unity 6 no longer exposes Arial.ttf as a built-in font; the old
            // lookup throws before the null-coalescing fallback can run.
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var p1Lane = CreateDirectionPanel(canvasObject.transform, "P1 Direction Lane", 0f);
            var p2Lane = CreateDirectionPanel(canvasObject.transform, "P2 Direction Lane", 0.5f);
            p1Lane.gameObject.AddComponent<DirectionNoteScheduler>().Configure(playerOne, p1Lane, solidSprite, font, playerOneCamera);
            p2Lane.gameObject.AddComponent<DirectionNoteScheduler>().Configure(playerTwo, p2Lane, solidSprite, font, playerTwoCamera);
        }

        private static RectTransform CreateDirectionPanel(Transform parent, string panelName, float anchorMinX)
        {
            var panelObject = new GameObject(panelName);
            panelObject.transform.SetParent(parent, false);
            var panel = panelObject.AddComponent<RectTransform>();
            panel.anchorMin = new Vector2(anchorMinX, 0f);
            panel.anchorMax = new Vector2(anchorMinX + 0.5f, 1f);
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;
            return panel;
        }

        private static Sprite CreateSolidSprite()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "Direction HUD Solid Pixel" };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
        }

        private void Update()
        {
            if (Keyboard.current?.cKey.wasPressedThisFrame == true) Recenter(playerOne);
            if (Keyboard.current?.vKey.wasPressedThisFrame == true) Recenter(playerTwo);
        }

        private static void Recenter(IMotionGestureSource source)
        {
            if (source is BrowserWandController browser) browser.Recenter();
        }

        private void OnGUI()
        {
            if (receiver == null) return;
            if (noteGame != null && !noteGame.ShowDiagnostics) return;
            var oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Screen.width / 1280f, Screen.height / 720f, 1f));
            if (GUI.Button(new Rect(495,645,290,34),"Open phone QR / localhost:8766")) Application.OpenURL("http://127.0.0.1:8766/pair");
            GUI.Box(new Rect(638, 0, 4, 720), GUIContent.none);
            DrawPlayerPanel(14, playerOne, "P1 - FIRST PERSON", "C");
            DrawPlayerPanel(654, playerTwo, "P2 - FIRST PERSON", "V");
            GUI.Label(new Rect(28, 690, 1220, 24), "Web: Safari / Chrome | sensor-driven virtual translation | C/V calibrate");
            GUI.matrix = oldMatrix;
        }

        private void DrawPlayerPanel(float x, IMotionGestureSource controller, string label, string key)
        {
            GUI.Box(new Rect(x, 14, 612, 206), label);
            var room = string.IsNullOrEmpty(receiver?.ActiveRoomId) ? "waiting" : receiver.ActiveRoomId;
            GUI.Label(new Rect(x + 12, 38, 585, 22), $"Room: {room}   |   Calibrate: {key} / phone button   |   Reach: {positionHemisphereRadius:F1}");
            DrawPlayerDebug(x + 12, 60, controller, label.Substring(0, 2));
        }

        private void DrawPlayerDebug(float x, float y, IMotionGestureSource controller, string label)
        {
            if (controller == null || !controller.TryGetLatestPacket(out var packet))
            {
                GUI.Label(new Rect(x, y, 490, 22), $"{label}: waiting for UDP motion data");
                return;
            }
            GUI.Label(new Rect(x, y, 490, 22), $"{label}: {(controller.IsConnected ? "connected" : "stale")}  speed {controller.Speed:F2}  angle {packet.alpha:F0}/{packet.beta:F0}/{packet.gamma:F0}");
            if (controller is BrowserWandController web)
                GUI.Label(new Rect(x,y+22,585,22), web.BrowserHasAcceleration ? "Web: orientation + linear acceleration" : "Web: orientation only (no linear acceleration)");
            GUI.Label(new Rect(x, y + 44, 585, 22), $"    origin {controller.VirtualOriginPosition.x:F2}, {controller.VirtualOriginPosition.y:F2}, {controller.VirtualOriginPosition.z:F2}   displacement {controller.VirtualDisplacement.magnitude:F2}");
            GUI.Label(new Rect(x, y + 66, 585, 22), $"    linear speed {controller.VirtualVelocity.magnitude:F2}   translation uses web virtual spring");
        }
    }
}
