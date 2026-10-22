using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace MusicGame.ARController
{
    /// <summary>IPv4 UDP discovery, room selection and a leased controller session.</summary>
    public sealed class LanGatewayClient : IDisposable
    {
        public sealed class Candidate
        {
            public string Name;
            public string RoomId;
            public bool Full;
            public IPEndPoint Endpoint;
        }

        [Serializable] private sealed class Request
        {
            public string type;
            public string requestId;
            public string clientId;
            public string roomId;
            public string playerId;
            public string sessionId;
            public int calibrationId;
        }
        [Serializable] private sealed class Room { public string roomId; public Player[] players; }
        [Serializable] private sealed class Player { public bool connected; }
        [Serializable] private sealed class Response
        {
            public string type;
            public string requestId;
            public string gatewayName;
            public int posePort;
            public Room[] rooms;
            public string roomId;
            public string playerId;
            public string sessionId;
            public string code;
            public int calibrationId;
        }

        public bool Joined { get; private set; }
        public string RoomId { get; private set; } = "";
        public string PlayerId { get; private set; } = "";
        public string SessionId { get; private set; } = "";
        public string Status { get; private set; } = "Not connected";
        public string GatewayAddress => endpoint?.Address.ToString() ?? "";
        public IReadOnlyList<Candidate> Candidates => candidates;
        public bool NeedsSelection { get; private set; }
        public event Action Connected;
        public event Action Disconnected;
        public event Action<int> CalibrationAcknowledged;

        private readonly string clientId = Guid.NewGuid().ToString("N");
        private readonly List<Candidate> candidates = new List<Candidate>();
        private UdpClient udp;
        private IPEndPoint endpoint;
        private string discoveryId;
        private string joinId;
        private int discoveryPort = 5006;
        private float nextDiscovery;
        private float selectAfter;
        private float nextJoin;
        private float nextHeartbeat;
        private float lastReply;
        private bool searching;
        private bool joining;
        private bool disposed;
        private string manualHost;
        private string manualRoom;

        public void StartDiscovery(int port = 5006)
        {
            Leave();
            discoveryPort = port;
            manualHost = null;
            manualRoom = null;
            candidates.Clear();
            NeedsSelection = false;
            discoveryId = Guid.NewGuid().ToString("N");
            searching = true;
            selectAfter = -1f;
            nextDiscovery = 0f;
            Status = "Searching LAN for gateway...";
            OpenSocket();
        }

        public void ConnectManual(string host, int port, string room)
        {
            Leave();
            NeedsSelection = false;
            candidates.Clear();
            searching = true;
            discoveryPort = port;
            manualHost = host.Trim();
            manualRoom = room.Trim().ToUpperInvariant();
            discoveryId = Guid.NewGuid().ToString("N");
            selectAfter = -1f;
            nextDiscovery = 0f;
            Status = "Contacting gateway...";
            OpenSocket();
        }

        private void OpenSocket()
        {
            if (udp != null || disposed) return;
            try { udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true }; }
            catch (Exception error) { Status = "Cannot open UDP: " + error.Message; }
        }

        public void Tick()
        {
            if (disposed) return;
            var now = Time.realtimeSinceStartup;
            if (udp == null) { if (now >= nextDiscovery) { nextDiscovery = now + 2f; OpenSocket(); } return; }
            try
            {
                for (var i = 0; i < 32 && udp.Available > 0; i++)
                {
                    var sender = new IPEndPoint(IPAddress.Any, 0);
                    var bytes = udp.Receive(ref sender);
                    if (bytes.Length > 16384) continue;
                    Response reply;
                    try { reply = JsonUtility.FromJson<Response>(Encoding.UTF8.GetString(bytes)); }
                    catch { continue; }
                    if (reply != null) HandleReply(reply, sender, now);
                }
            }
            catch (SocketException error) { Status = "UDP receive: " + error.Message; }
            if (Joined)
            {
                if (now - lastReply > 12f) { StartDiscovery(discoveryPort); Status = "Connection lost; searching again..."; return; }
                if (now >= nextHeartbeat)
                {
                    nextHeartbeat = now + 2f;
                    SendControl("phone-heartbeat");
                }
                return;
            }
            if (joining)
            {
                if (now >= nextJoin)
                {
                    nextJoin = now + 2f;
                    Send(new Request { type = "discover-join", requestId = joinId, clientId = clientId, roomId = RoomId });
                }
                if (now - lastReply > 10f) StartDiscovery(discoveryPort);
                return;
            }
            if (!searching) return;
            if (selectAfter > 0 && now >= selectAfter)
            {
                // Wait briefly for other PCs; never silently choose an unrelated room.
                searching = false;
                if (candidates.Count == 1 && !candidates[0].Full) Select(candidates[0]);
                else { NeedsSelection = true; Status = candidates.Count == 1 ? "Room full; retry after a player leaves." : "Choose the computer / room below."; }
                return;
            }
            if (now >= nextDiscovery)
            {
                nextDiscovery = now + 2f;
                var request = new Request { type = "discover", requestId = discoveryId };
                if (!string.IsNullOrEmpty(manualHost))
                {
                    try
                    {
                        // Manual fallback accepts a literal IPv4; no frame-blocking DNS lookup.
                        var address = IPAddress.Parse(manualHost);
                        SendTo(request, new IPEndPoint(address, discoveryPort));
                    }
                    catch { Status = "Enter the computer's IPv4 address (no http://)."; searching = false; }
                }
                else Broadcast(request);
            }
        }

        private void HandleReply(Response reply, IPEndPoint sender, float now)
        {
            if (reply.type == "discover-response" && searching && reply.requestId == discoveryId && reply.posePort == sender.Port)
            {
                if (reply.rooms == null) return;
                foreach (var room in reply.rooms)
                {
                    if (string.IsNullOrEmpty(room.roomId)) continue;
                    if (!string.IsNullOrEmpty(manualRoom) && room.roomId != manualRoom) continue;
                    var existing = candidates.Find(item => item.Endpoint.Equals(sender) && item.RoomId == room.roomId);
                    if (existing != null) continue;
                    var occupied = 0;
                    foreach (var player in room.players ?? Array.Empty<Player>()) if (player.connected) occupied++;
                    candidates.Add(new Candidate { Name = reply.gatewayName, RoomId = room.roomId, Full = occupied >= 2, Endpoint = sender });
                }
                if (candidates.Count > 0 && selectAfter < 0) selectAfter = now + 1f;
                if (candidates.Count == 0 && !string.IsNullOrEmpty(manualRoom)) Status = "Room not found. Check room code or leave it blank.";
                return;
            }
            if (endpoint == null || !endpoint.Equals(sender)) return;
            if (reply.type == "join-response" && joining && reply.requestId == joinId && reply.roomId == RoomId && !string.IsNullOrEmpty(reply.sessionId) && (reply.playerId == "P1" || reply.playerId == "P2"))
            {
                joining = false;
                Joined = true;
                PlayerId = reply.playerId;
                SessionId = reply.sessionId;
                lastReply = now;
                nextHeartbeat = 0f;
                Status = "Connected";
                Connected?.Invoke();
            }
            else if (reply.type == "join-error" && joining && reply.requestId == joinId)
            {
                joining = false;
                NeedsSelection = true;
                Status = "Cannot join: " + reply.code + ". Retry or choose another room.";
            }
            else if (reply.type == "heartbeat-response" && Joined && reply.sessionId == SessionId) lastReply = now;
            else if (reply.type == "calibration-response" && Joined && reply.sessionId == SessionId)
            {
                lastReply = now;
                CalibrationAcknowledged?.Invoke(reply.calibrationId);
            }
        }

        public void Select(Candidate candidate)
        {
            endpoint = candidate.Endpoint;
            RoomId = candidate.RoomId;
            joinId = Guid.NewGuid().ToString("N");
            joining = true;
            searching = false;
            NeedsSelection = false;
            nextJoin = 0f;
            lastReply = Time.realtimeSinceStartup;
            Status = "Joining " + candidate.Name + " / " + RoomId + "...";
        }

        private void Broadcast(Request request)
        {
            var targets = new HashSet<string> { "255.255.255.255" };
            try
            {
                foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var address in network.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork || address.IPv4Mask == null) continue;
                        var ip = address.Address.GetAddressBytes();
                        var mask = address.IPv4Mask.GetAddressBytes();
                        var broadcast = new byte[4];
                        for (var i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | (byte)~mask[i]);
                        targets.Add(new IPAddress(broadcast).ToString());
                    }
                }
            }
            catch { /* Some Android runtimes only expose the limited broadcast route. */ }
            foreach (var target in targets) SendTo(request, new IPEndPoint(IPAddress.Parse(target), discoveryPort));
        }

        public void SendControl(string type, int calibrationId = 0) => Send(new Request { type = type, roomId = RoomId, playerId = PlayerId, sessionId = SessionId, calibrationId = calibrationId });
        public void Send(object payload) { if (endpoint != null) SendTo(payload, endpoint); }
        private void SendTo(object payload, IPEndPoint target)
        {
            if (udp == null) return;
            try { var bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload)); udp.Send(bytes, bytes.Length, target); }
            catch (SocketException error) { Status = "UDP send: " + error.Message; }
        }

        private void Leave()
        {
            if (Joined) SendControl("phone-leave");
            var wasJoined = Joined;
            Joined = false;
            joining = false;
            RoomId = PlayerId = SessionId = "";
            endpoint = null;
            if (wasJoined) Disconnected?.Invoke();
        }
        public void Dispose()
        {
            if (disposed) return;
            Leave();
            disposed = true;
            udp?.Close();
            udp = null;
        }
    }
}
