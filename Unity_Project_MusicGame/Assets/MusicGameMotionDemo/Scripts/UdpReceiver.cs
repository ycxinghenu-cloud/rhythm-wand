using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>Receives local browser relay packets on a background thread.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class UdpReceiver : MonoBehaviour
    {
        [SerializeField] private int port = 5005;
        [Tooltip("Leave empty to adopt the first room that sends data.")]
        [SerializeField] private string expectedRoomId = "";

        private readonly ConcurrentQueue<string> receivedJson = new ConcurrentQueue<string>();
        private readonly Dictionary<string, PlayerMotionSample> samples = new Dictionary<string, PlayerMotionSample>();
        private UdpClient client;
        private Thread receiveThread;
        private readonly Dictionary<string, float> ackTimes = new Dictionary<string, float>();
        private volatile bool isRunning;

        public string ActiveRoomId { get; private set; } = "";
        public event Action<string> CalibrationRequested;

        private void Awake()
        {
            Application.runInBackground = true;
            StartReceiver();
        }

        private void Update()
        {
            while (receivedJson.TryDequeue(out var json))
            {
                MotionPacket packet;
                try { packet = JsonUtility.FromJson<MotionPacket>(json); }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Ignoring malformed UDP packet: {exception.Message}");
                    continue;
                }
                if (packet == null || (packet.playerId != "P1" && packet.playerId != "P2")) continue;
                if (packet.type != "browser-motion" || !BrowserPoseMapper.IsValid(packet)) continue;
                if (!AcceptRoom(packet.roomId)) continue;
                Apply(packet);
            }
        }

        public bool TryGetSample(string playerId, out PlayerMotionSample sample) => samples.TryGetValue(playerId, out sample);

        public bool TryConsumeCast(string playerId, out MotionPacket packet)
        {
            packet = null;
            if (!samples.TryGetValue(playerId, out var sample) || sample.CastEvents.Count == 0) return false;
            packet = sample.CastEvents.Dequeue();
            return true;
        }

        public bool IsFresh(PlayerMotionSample sample, float timeoutSeconds = 0.5f) =>
            sample != null && sample.Connected && Time.unscaledTime - sample.LastReceivedRealtime <= timeoutSeconds;

        public void SendCastHit(MotionPacket press)
        {
            var hit = new MotionPacket {
                type = "cast-hit", playerId = press.playerId, streamId = press.streamId, eventId = press.eventId
            };
            SendToRelay(press.ackPort, hit);
        }

        private void SendToRelay(int relayPort, MotionPacket message)
        {
            if (relayPort <= 1024 || relayPort > 65535) return;
            var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
            try { client?.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, relayPort)); }
            catch (SocketException) { }
        }

        private bool AcceptRoom(string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId)) return false;
            var desired = expectedRoomId.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(desired) && !string.Equals(desired, roomId, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(ActiveRoomId)) ActiveRoomId = roomId;
            return string.Equals(ActiveRoomId, roomId, StringComparison.OrdinalIgnoreCase);
        }

        private void Apply(MotionPacket packet)
        {
            if (packet.type != "browser-motion" || !BrowserPoseMapper.IsValid(packet)) return;
            if (!samples.TryGetValue(packet.playerId, out var sample))
            {
                sample = new PlayerMotionSample();
                samples.Add(packet.playerId, sample);
            }
            if (!string.IsNullOrEmpty(packet.streamId) && sample.StreamId != packet.streamId)
                ResetStream(sample, packet.streamId);
            if (packet.seq <= sample.LastSequence) return;
            if (packet.calibrationId < sample.CalibrationId) return;
            bool canCast=sample.LastSequence>=0 && packet.calibrationId==sample.CalibrationId;
            if (packet.calibrationId > sample.CalibrationId)
            {
                sample.CalibrationId = packet.calibrationId;
                sample.CalibrationRevision++;
                sample.CastEvents.Clear();
                CalibrationRequested?.Invoke(packet.playerId);
            }
            sample.LastSequence = packet.seq;
            // AI辅助：队友按席位维护事件序号，只将当前校准下足够新鲜的首次按键放入判定队列。
            if(packet.eventId>sample.LastCastId) {
                sample.LastCastId=packet.eventId;
                long age=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-packet.serverTimestamp;
                if(canCast && age>=-100 && age<=200 && packet.castAgeMs>=0 && packet.castAgeMs<=120) {
                    while(sample.CastEvents.Count>=8)sample.CastEvents.Dequeue();
                    sample.CastEvents.Enqueue(packet);
                }
            }
            sample.Packet = packet;
            sample.Connected = true;
            // All consumers in Update, LateUpdate and OnGUI agree on freshness even during a slow frame.
            sample.LastReceivedRealtime = Time.unscaledTime;
            sample.ReceivedInWindow++;
            if (packet.ackPort > 1024 && packet.ackPort < 65536 &&
                (!ackTimes.TryGetValue(packet.playerId, out var lastAck) || Time.realtimeSinceStartup-lastAck > .25f))
            {
                ackTimes[packet.playerId] = Time.realtimeSinceStartup;
                var ack = new MotionPacket { type="browser-ack", playerId=packet.playerId, streamId=packet.streamId, seq=packet.seq };
                SendToRelay(packet.ackPort, ack);
            }
            var elapsed = Time.realtimeSinceStartup - sample.RateWindowStart;
            if (elapsed >= 1f)
            {
                sample.ReceiveHz = sample.ReceivedInWindow / elapsed;
                sample.ReceivedInWindow = 0;
                sample.RateWindowStart = Time.realtimeSinceStartup;
            }
        }

        private static void ResetStream(PlayerMotionSample sample, string streamId)
        {
            sample.StreamId = streamId;
            sample.CalibrationId = -1;
            sample.LastSequence = -1;
            sample.LastCastId = 0;
            sample.Packet = null;
            sample.CastEvents.Clear();
            sample.RateWindowStart = Time.realtimeSinceStartup;
            sample.ReceivedInWindow = 0;
            sample.ReceiveHz = 0f;
        }

        private void StartReceiver()
        {
            try
            {
                client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                isRunning = true;
                receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "Motion UDP Receiver" };
                receiveThread.Start();
                Debug.Log($"Motion UDP listener started at 127.0.0.1:{port}");
            }
            catch (Exception exception) { Debug.LogError($"Cannot bind motion UDP port {port}: {exception.Message}"); }
        }

        private void ReceiveLoop()
        {
            var endpoint = new IPEndPoint(IPAddress.Any, 0);
            while (isRunning)
            {
                try
                {
                    var bytes = client.Receive(ref endpoint);
                    if (bytes.Length <= 2048)
                    {
                        // Avoid replaying seconds of stale movement after a desktop stall.
                        while (receivedJson.Count >= 240) receivedJson.TryDequeue(out _);
                        receivedJson.Enqueue(Encoding.UTF8.GetString(bytes));
                    }
                }
                catch (SocketException) when (!isRunning) { }
                // Windows reports a closed local ACK destination as an ICMP reset
                // on the receive socket. The next player's input remains valid.
                catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionReset) { }
                catch (ObjectDisposedException) when (!isRunning) { }
                catch (Exception exception) { Debug.LogWarning($"Motion UDP receive error: {exception.Message}"); }
            }
        }

        private void OnDestroy()
        {
            isRunning = false;
            client?.Close();
            if (receiveThread != null && receiveThread.IsAlive) receiveThread.Join(250);
        }
    }
}
