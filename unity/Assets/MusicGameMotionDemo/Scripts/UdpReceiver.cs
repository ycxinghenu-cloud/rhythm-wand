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
    /// <summary>
    /// Receives packets only from the local Node gateway. Network I/O stays on a
    /// background thread; Unity-facing state is updated during Update().
    /// </summary>
    public sealed class UdpReceiver : MonoBehaviour
    {
        [SerializeField] private int port = 5005;
        [Tooltip("Leave empty to adopt the first room that sends data. Set it to a room code to filter traffic.")]
        [SerializeField] private string expectedRoomId = "";

        private readonly ConcurrentQueue<string> receivedJson = new ConcurrentQueue<string>();
        private readonly Dictionary<string, PlayerMotionSample> samples = new Dictionary<string, PlayerMotionSample>();
        private UdpClient client;
        private Thread receiveThread;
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

                if (packet == null || string.IsNullOrWhiteSpace(packet.playerId)) continue;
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

        public bool IsFresh(PlayerMotionSample sample, float timeoutSeconds = 0.5f)
        {
            return sample != null && sample.Connected && Time.realtimeSinceStartup - sample.LastReceivedRealtime <= timeoutSeconds;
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
            if (!samples.TryGetValue(packet.playerId, out var sample))
            {
                sample = new PlayerMotionSample();
                samples.Add(packet.playerId, sample);
            }

            if (packet.type == "calibrate")
            {
                if (!string.IsNullOrEmpty(packet.streamId) && sample.StreamId != packet.streamId)
                    ResetStream(sample, packet.streamId);
                if (packet.calibrationId > 0 && packet.calibrationId <= sample.CalibrationId) return;
                sample.CalibrationId = packet.calibrationId;
                sample.CalibrationRevision++;
                sample.Packet = null;
                sample.CastEvents.Clear();
                CalibrationRequested?.Invoke(packet.playerId);
                return;
            }

            if (packet.type == "player-status")
            {
                sample.Connected = packet.connected;
                if (!packet.connected)
                {
                    // A fresh browser session may restart its sequence at 0.
                    // Clear the old stream marker so the first packet after a
                    // reconnect is accepted instead of being discarded.
                    sample.Packet = null;
                    sample.LastSequence = -1;
                    sample.CalibrationId = -1;
                    sample.StreamId = null;
                }
                return;
            }

            if (packet.type == "cast")
            {
                if (sample.CastEvents.Count < 8) sample.CastEvents.Enqueue(packet);
                sample.Connected = true;
                sample.LastReceivedRealtime = Time.realtimeSinceStartup;
                return;
            }

            if (packet.type != "motion" && packet.type != "ar-pose") return;
            if (!string.IsNullOrEmpty(packet.streamId) && sample.StreamId != packet.streamId)
                ResetStream(sample, packet.streamId);
            if (packet.seq <= sample.LastSequence) return;
            if (packet.type == "ar-pose")
            {
                if (packet.calibrationId < sample.CalibrationId) return;
                if (packet.calibrationId > sample.CalibrationId)
                {
                    sample.CalibrationId = packet.calibrationId;
                    sample.CalibrationRevision++;
                    sample.CastEvents.Clear();
                    CalibrationRequested?.Invoke(packet.playerId);
                }
            }
            sample.LastSequence = packet.seq;
            sample.Packet = packet;
            sample.Connected = true;
            sample.LastReceivedRealtime = Time.realtimeSinceStartup;
            sample.ReceivedInWindow++;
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
            catch (Exception exception)
            {
                Debug.LogError($"Cannot bind motion UDP port {port}: {exception.Message}");
            }
        }

        private void ReceiveLoop()
        {
            var endpoint = new IPEndPoint(IPAddress.Any, 0);
            while (isRunning)
            {
                try
                {
                    var bytes = client.Receive(ref endpoint);
                    if (bytes.Length > 2048) continue;
                    receivedJson.Enqueue(Encoding.UTF8.GetString(bytes));
                }
                catch (SocketException) when (!isRunning) { }
                catch (ObjectDisposedException) when (!isRunning) { }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Motion UDP receive error: {exception.Message}");
                }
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
