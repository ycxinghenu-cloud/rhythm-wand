using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using PveEnvironment.CombatVFX;

namespace PveEnvironment
{
    public sealed class PveBattleSession : MonoBehaviour
    {
        public static PveBattleSession Instance { get; private set; }
        public static readonly string[] SceneIds = { "GreatHall", "ForbiddenForest", "Chamber", "BattleBridge" };
        public static readonly string[] SceneNames = { "PVE_Environment_Prototype", "PVE_ForbiddenForest_Prototype", "PVE_Chamber_Prototype", "PVE_BattleBridge_Prototype" };
        public string Mode { get; private set; } = "dual";
        public string RoomId { get; private set; } = "";
        public string SongId { get; private set; } = "";
        public bool Loading { get; private set; }
        public PveBattleStats Stats { get; private set; }
        public PveBattleStats PlayerOneStats => Stats;
        public PveBattleStats PlayerTwoStats { get; private set; }

        /// <summary>Main-thread display API; IDs match MotionInput.playerId. Stats remains the P1 alias.</summary>
        public PveBattleStats GetPlayerStats(string playerId) => playerId switch
        {
            "P1" => PlayerOneStats,
            "P2" => PlayerTwoStats,
            _ => throw new ArgumentException("Expected player ID P1 or P2.", nameof(playerId))
        };

        /// <summary>Call when gameplay begins a new round. Preview scene/mode changes do not reset data.</summary>
        public void ResetRound()
        {
            PlayerOneStats.ResetRound();
            PlayerTwoStats.ResetRound();
        }
        public string CurrentSceneId => SceneIds[Mathf.Max(0, Array.IndexOf(SceneNames, SceneManager.GetActiveScene().name))];
        public event Action<MotionInput> MotionReceived;
        public event Action<string> CalibrationRequested;
        private readonly Dictionary<string, MotionInput> players = new();
        private readonly Dictionary<string, float> lastMotion = new();
        private UdpClient socket;
        private IPEndPoint gateway;
        private string token, requestedScene;
        private int lastCommandId;
        private float nextStatus, lastGatewayPing;
        private bool launched, quitting, explicitScene, explicitMode;
        private PveViewModeController view;
        private PveBattleNavigation navigation;
        public PveBattleVfxController CombatVfx { get; private set; }

        public int ConnectedPlayers
        {
            get
            {
                var count = 0;
                foreach (var entry in lastMotion)
                    if (Time.realtimeSinceStartup - entry.Value < 3 && (Mode == "dual" || entry.Key == "P1")) count++;
                return count;
            }
        }
        public bool TryGetMotion(string playerId, out MotionInput sample) => players.TryGetValue(playerId, out sample);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance == null) new GameObject("PVE_BattleSession").AddComponent<PveBattleSession>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            var args = Environment.GetCommandLineArgs();
            string Read(string key, string fallback = "")
            {
                var index = Array.IndexOf(args, key);
                return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
            }
            explicitMode = Array.IndexOf(args, "--rw-mode") >= 0;
            Mode = Read("--rw-mode", "dual") == "single" ? "single" : "dual";
            RoomId = Read("--rw-room"); SongId = Read("--rw-song"); token = Read("--rw-token");
            requestedScene = Read("--rw-scene", "GreatHall");
            explicitScene = Array.IndexOf(args, "--rw-scene") >= 0;
            if (Array.IndexOf(SceneIds, requestedScene) < 0) requestedScene = "GreatHall";
            launched = token.Length > 0 && int.TryParse(Read("--rw-reply-port"), out _);
            if (launched)
            {
                gateway = new IPEndPoint(IPAddress.Loopback, int.Parse(Read("--rw-reply-port")));
                try
                {
                    socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, int.Parse(Read("--rw-udp-port", "5005"))));
                    // Nonblocking main-thread polling; no background thread or
                    // scene-owned listener survives accidentally after a reload.
                    socket.Client.Blocking = false;
                    lastGatewayPing = Time.realtimeSinceStartup;
                }
                catch (Exception error) { Debug.LogError("Battle UDP initialization failed: " + error.Message); Application.Quit(2); }
            }
            SceneManager.sceneLoaded += SceneLoaded;
            Stats = gameObject.AddComponent<PveBattleStats>();
            var secondPlayer = new GameObject("P2_Stats");
            secondPlayer.transform.SetParent(transform, false);
            PlayerTwoStats = secondPlayer.AddComponent<PveBattleStats>();
            navigation = gameObject.AddComponent<PveBattleNavigation>();
        }

        private void SceneLoaded(Scene scene, LoadSceneMode loadMode)
        {
            view = FindFirstObjectByType<PveViewModeController>();
            if (view != null)
            {
                if (!Application.isEditor || explicitMode) view.SetSinglePlayer(Mode == "single");
                else Mode = view.IsSinglePlayer ? "single" : "dual";
            }
            CombatVfx = PveBattleVfxController.AttachToScene();
            navigation.BindScene();
        }

        private IEnumerator Start()
        {
            yield return null;
            if ((launched || explicitScene) && CurrentSceneId != requestedScene) SwitchScene(requestedScene);
            requestedScene = null;
        }

        private void Update()
        {
            if (view != null) Mode = view.IsSinglePlayer ? "single" : "dual";
            if (socket != null)
            {
                for (var i = 0; i < 180 && socket.Available > 0; i++)
                {
                    var sender = new IPEndPoint(IPAddress.Any, 0);
                    try { Receive(Encoding.UTF8.GetString(socket.Receive(ref sender)), sender); }
                    catch (SocketException) { break; }
                    catch (Exception error) { Debug.LogWarning("Ignored invalid battle packet: " + error.Message); }
                }
                if (Time.realtimeSinceStartup >= nextStatus)
                {
                    nextStatus = Time.realtimeSinceStartup + 0.25f;
                    SendState();
                }
                if (Time.realtimeSinceStartup - lastGatewayPing > 30) ReturnToMenu();
            }
        }

        private void Receive(string json, IPEndPoint sender)
        {
            var packet = JsonUtility.FromJson<MotionInput>(json);
            if (packet == null) return;
            if (packet.type == "battle-command")
            {
                if (packet.token != token || !sender.Address.Equals(IPAddress.Loopback) || sender.Port != gateway.Port) return;
                lastGatewayPing = Time.realtimeSinceStartup;
                if (packet.action == "ping") return;
                if (packet.commandId <= lastCommandId) return;
                // Do not acknowledge out-of-order commands; the gateway retries.
                if (packet.commandId != lastCommandId + 1) return;
                lastCommandId = packet.commandId;
                var selectedPlayer = packet.playerId == "P2" && Mode != "single" ? "P2" : "P1";
                var hit = CombatVfx != null ? CombatVfx.GetBossHit(selectedPlayer) : null;
                var form = CombatVfx != null ? CombatVfx.GetBossForm(selectedPlayer) : null;
                switch (packet.action)
                {
                    case "scene": SwitchScene(packet.value); break;
                    case "mode": if (view != null) view.SetSinglePlayer(packet.value == "single"); Mode = packet.value == "single" ? "single" : "dual"; break;
                    case "attack": if (hit != null) { if (packet.value == "fire") hit.PlayFireAttack(); else hit.PlayNormalAttack(); } break;
                    case "form": if (form != null) { if (packet.value == "damaged") form.SetDamagedForm(); else form.SetNormalForm(); } break;
                    case "quit": ReturnToMenu(); break;
                }
                SendState();
                return;
            }
            if (packet.roomId != RoomId || (packet.playerId != "P1" && packet.playerId != "P2") || (Mode == "single" && packet.playerId == "P2")) return;
            if (packet.type == "player-status")
            {
                if (!packet.connected) { players.Remove(packet.playerId); lastMotion.Remove(packet.playerId); }
                else lastMotion[packet.playerId] = Time.realtimeSinceStartup;
            }
            else if (packet.type == "motion")
            {
                if (players.TryGetValue(packet.playerId, out var old) && packet.seq <= old.seq) return;
                players[packet.playerId] = packet;
                lastMotion[packet.playerId] = Time.realtimeSinceStartup;
                MotionReceived?.Invoke(packet);
            }
            else if (packet.type == "calibrate") CalibrationRequested?.Invoke(packet.playerId);
            else if (packet.type == "cast" && packet.pressed && !Loading)
                CombatVfx?.GetBossHit(packet.playerId).PlayNormalAttack();
        }

        public void SwitchScene(string sceneId)
        {
            if (Loading || quitting || Array.IndexOf(SceneIds, sceneId) < 0 || sceneId == CurrentSceneId) return;
            if (view != null) Mode = view.IsSinglePlayer ? "single" : "dual";
            StartCoroutine(LoadScene(sceneId));
        }

        private IEnumerator LoadScene(string sceneId)
        {
            Loading = true;
            if (CombatVfx != null) CombatVfx.StopAll();
            navigation.Refresh();
            SendState();
            yield return SceneManager.LoadSceneAsync(SceneNames[Array.IndexOf(SceneIds, sceneId)]);
            // Normal scene defaults reset form/fire; session, room and mode persist.
            yield return Resources.UnloadUnusedAssets();
            Loading = false;
            navigation.Refresh();
            SendState();
        }

        public void ReturnToMenu()
        {
            if (quitting) return;
            quitting = true;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SendState()
        {
            if (socket == null || gateway == null) return;
            var feedback = CombatVfx != null ? CombatVfx.GetBossHit("P1") : null;
            var form = CombatVfx != null ? CombatVfx.GetBossForm("P1") : null;
            var cameras = 0;
            foreach (var camera in Camera.allCameras) if (camera.enabled) cameras++;
            var state = new BattleState { token = token, mode = Mode, sceneId = CurrentSceneId, loading = Loading,
                lastCommandId = lastCommandId, hitCount = feedback != null ? feedback.DeliveredHitCount + CombatVfx.GetBossHit("P2").DeliveredHitCount : 0,
                damaged = form != null && form.IsDamaged, activeCameras = cameras, playerCount = ConnectedPlayers };
            var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(state));
            try { socket.Send(bytes, bytes.Length, gateway); } catch (SocketException) { }
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= SceneLoaded;
            socket?.Close(); socket = null; Instance = null;
        }

        [Serializable] private sealed class BattleState
        {
            public string type = "battle-state", token, mode, sceneId;
            public bool loading, damaged;
            public int lastCommandId, hitCount, activeCameras, playerCount;
        }
        // Field names retain the existing gateway motion/calibration protocol.
        [Serializable] public sealed class MotionInput
        {
            public string type, roomId, playerId, token, action, value;
            public int commandId;
            public long seq, clientTimestamp, serverTimestamp;
            public bool connected, pressed;
            public float alpha, beta, gamma, screenAngle;
            public VectorSample rotationRate, acceleration, accelerationIncludingGravity;
        }
        [Serializable] public sealed class VectorSample { public float x, y, z, alpha, beta, gamma; public bool available; }
    }
}
