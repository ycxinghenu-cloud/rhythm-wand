import dgram from "node:dgram";
import { WebSocket } from "ws";

const baseUrl = process.env.GATEWAY_URL ?? "ws://127.0.0.1:8080/ws";
const udp = dgram.createSocket("udp4");
const received = new Set();
let roomId;
let clients = [];
let seq = 0;

const stop = (code = 0) => {
  clients.forEach((client) => client.close());
  udp.close();
  process.exit(code);
};
const timeout = setTimeout(() => {
  console.error("Timed out waiting for P1/P2 UDP packets.");
  stop(1);
}, 5000);

udp.on("message", (data) => {
  const packet = JSON.parse(data.toString());
  if (packet.type !== "motion") return;
  received.add(packet.playerId);
  console.log(`UDP ${packet.playerId} seq=${packet.seq} alpha=${packet.alpha}`);
  if (received.has("P1") && received.has("P2")) {
    clearTimeout(timeout);
    console.log("Two-player gateway simulation passed.");
    stop(0);
  }
});
udp.bind(5005, "127.0.0.1");

const host = new WebSocket(baseUrl);
host.on("open", () => host.send(JSON.stringify({ type: "create-room" })));
host.on("message", (raw) => {
  const message = JSON.parse(raw);
  if (message.type !== "room-created") return;
  roomId = message.roomId;
  for (let i = 0; i < 2; i++) {
    const client = new WebSocket(baseUrl);
    clients.push(client);
    client.on("open", () => client.send(JSON.stringify({ type: "join-controller", roomId })));
    client.on("message", (welcomeRaw) => {
      const welcome = JSON.parse(welcomeRaw);
      if (welcome.type !== "controller-welcome") return;
      client.send(JSON.stringify({
        type: "motion",
        seq: ++seq,
        timestamp: Date.now(),
        alpha: welcome.playerId === "P1" ? 12 : 180,
        beta: 15,
        gamma: 5,
        screenAngle: 0,
        rotationRate: { alpha: 1, beta: 2, gamma: 3 },
        acceleration: { x: 1.2, y: 0, z: -0.4, available: true },
        accelerationIncludingGravity: { x: 1.2, y: 9.8, z: -0.4 }
      }));
    });
  }
});
