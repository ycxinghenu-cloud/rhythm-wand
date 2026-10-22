import dgram from "node:dgram";
import fs from "node:fs";
import http from "node:http";
import https from "node:https";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import crypto from "node:crypto";
import QRCode from "qrcode";
import { WebSocketServer, WebSocket } from "ws";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const publicDirectory = path.join(__dirname, "public");
const httpPort = Number(process.env.PORT ?? 8080);
const unityUdpHost = process.env.UNITY_UDP_HOST ?? "127.0.0.1";
const unityUdpPort = Number(process.env.UNITY_UDP_PORT ?? 5005);
const phonePoseUdpPort = Number(process.env.PHONE_POSE_UDP_PORT ?? 5006);
const maxMotionPacketsPerSecond = 90;
const roomCodeLength = 5;

const udp = dgram.createSocket("udp4");
const phonePoseUdp = dgram.createSocket("udp4");
const rooms = new Map();
const phonePoseLastAt = new Map();
const udpLeaseTimeoutMs = 15000;
let activeRoomCode = null;
let isShuttingDown = false;
let parentWatchdog;

function localAddresses() {
  const result = [];
  for (const [interfaceName, addresses] of Object.entries(os.networkInterfaces())) {
    for (const address of addresses ?? []) {
      if (address.family === "IPv4" && !address.internal) result.push({ interfaceName, address: address.address });
    }
  }
  // Prefer the physical Wi-Fi/hotspot interface over VPN/tunnel adapters.
  // Interface names vary by Windows language, so use several common hints.
  return result.sort((left, right) => addressPriority(left) - addressPriority(right));
}

function isPrivateLan(address) {
  return /^192\.168\./.test(address) || /^10\./.test(address) || /^172\.(1[6-9]|2\d|3[01])\./.test(address);
}

function addressPriority(entry) {
  const name = entry.interfaceName.toLowerCase();
  if (/(wlan|wi[- ]?fi|wireless|无线|热点|mobile)/i.test(name)) return 0;
  if (/^192\.168\./.test(entry.address)) return 1;
  if (isPrivateLan(entry.address)) return 2;
  if (/(radmin|vpn|virtual|tap|tun|vmware|hyper-v)/i.test(name)) return 100;
  return 50;
}

function localAddress() {
  const addresses = localAddresses();
  // Treat HOST_IP as a temporary hint only. If a network switch made it stale,
  // fall back to the freshly detected interface instead of reusing old QR URLs.
  if (process.env.HOST_IP && addresses.some((entry) => entry.address === process.env.HOST_IP)) return process.env.HOST_IP;
  return addresses.find((entry) => isPrivateLan(entry.address))?.address
    ?? addresses[0]?.address
    ?? "127.0.0.1";
}

function publicOrigin(request) {
  // Never reuse request.headers.host here: after a Wi-Fi/hotspot switch the
  // host page may still be open at an old address. Always build fresh links
  // from the current preferred physical LAN/WLAN interface.
  const protocol = usingHttps ? "https" : "http";
  return `${protocol}://${localAddress()}:${httpPort}`;
}

function makeRoomCode() {
  const alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
  let code = "";
  do {
    code = Array.from({ length: roomCodeLength }, () => alphabet[Math.floor(Math.random() * alphabet.length)]).join("");
  } while (rooms.has(code));
  return code;
}

function sendJson(socket, payload) {
  if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify(payload));
}

function sendToUnity(payload) {
  const bytes = Buffer.from(JSON.stringify({ ...payload, serverTimestamp: Date.now() }));
  udp.send(bytes, unityUdpPort, unityUdpHost);
}

function sendPhoneUdp(payload, address, port) {
  const bytes = Buffer.from(JSON.stringify(payload));
  phonePoseUdp.send(bytes, port, address, (error) => {
    if (error && !isShuttingDown) console.warn(`Phone UDP reply: ${error.message}`);
  });
}

function createRoom(code = makeRoomCode()) {
  const room = { code, players: new Map(), hosts: new Set() };
  rooms.set(code, room);
  activeRoomCode ??= code;
  return room;
}

function ensureActiveRoom() {
  if (activeRoomCode && rooms.has(activeRoomCode)) return rooms.get(activeRoomCode);
  return createRoom();
}

function discoveryRooms() {
  return [...rooms.values()].map((room) => ({
    roomId: room.code,
    active: room.code === activeRoomCode,
    players: ["P1", "P2"].map((playerId) => ({ playerId, connected: room.players.has(playerId) }))
  }));
}

function autoJoinUdp(room, address, port, clientId) {
  const normalizedClientId = String(clientId ?? "").trim().slice(0, 80);
  if (!normalizedClientId) return null;
  for (const [playerId, player] of room.players) {
    if (player.udp?.clientId === normalizedClientId && player.udp.address === address && player.udp.port === port) {
      player.udp.lastSeen = Date.now();
      return { playerId, sessionId: player.udp.sessionId };
    }
  }
  for (const playerId of ["P1", "P2"]) {
    if (room.players.has(playerId)) continue;
    const sessionId = crypto.randomUUID();
    room.players.set(playerId, {
      socket: null,
      lastMotionAt: 0,
      lastCastAt: 0,
      udp: { address, port, clientId: normalizedClientId, sessionId, streamId: crypto.randomUUID(), calibrationId: 0, lastSeen: Date.now() }
    });
    sendToUnity({ type: "player-status", roomId: room.code, playerId, connected: true });
    broadcastRoomStatus(room);
    return { playerId, sessionId };
  }
  return null;
}

function handlePhoneDiscovery(message, rinfo) {
  let request;
  try { request = JSON.parse(message.toString("utf8")); } catch { return false; }
  if (!request || typeof request !== "object" || Array.isArray(request)) return false;
  if (request.type === "discover") {
    const room = ensureActiveRoom();
    sendPhoneUdp({
      type: "discover-response",
      requestId: String(request.requestId ?? ""),
      gatewayName: os.hostname(),
      posePort: phonePoseUdpPort,
      rooms: discoveryRooms(),
      suggestedRoomId: room.code
    }, rinfo.address, rinfo.port);
    return true;
  }
  if (request.type === "discover-join") {
    const roomId = String(request.roomId ?? activeRoomCode ?? "").trim().toUpperCase();
    const room = rooms.get(roomId);
    const joined = room && autoJoinUdp(room, rinfo.address, rinfo.port, request.clientId);
    sendPhoneUdp({
      type: joined ? "join-response" : "join-error",
      requestId: String(request.requestId ?? ""),
      roomId,
      playerId: joined?.playerId,
      sessionId: joined?.sessionId,
      posePort: phonePoseUdpPort,
      code: joined ? undefined : (!room ? "unknown-room" : "room-full")
    }, rinfo.address, rinfo.port);
    return true;
  }
  if (request.type === "phone-heartbeat") {
    const room = rooms.get(String(request.roomId ?? "").trim().toUpperCase());
    const player = room?.players.get(String(request.playerId ?? "").trim().toUpperCase());
    if (player?.udp && player.udp.sessionId === request.sessionId && player.udp.address === rinfo.address && player.udp.port === rinfo.port) {
      player.udp.lastSeen = Date.now();
      sendPhoneUdp({ type: "heartbeat-response", sessionId: request.sessionId }, rinfo.address, rinfo.port);
      return true;
    }
  }
  return false;
}

function finiteNumber(value, fallback = 0) {
  return typeof value === "number" && Number.isFinite(value) ? value : fallback;
}

function diagnosticVector(value, rotation = false) {
  const keys = rotation ? ["x", "y", "z", "w"] : ["x", "y", "z"];
  if (!value || !keys.every((key) => typeof value[key] === "number" && Number.isFinite(value[key]))) return undefined;
  return Object.fromEntries(keys.map((key) => [key, value[key]]));
}

function forwardPhonePose(message, rinfo) {
  let pose;
  try { pose = JSON.parse(message.toString("utf8")); }
  catch { return; }
  if (!pose || typeof pose !== "object" || Array.isArray(pose)) return;
  const roomId = String(pose.roomId ?? "").trim().toUpperCase();
  const playerId = String(pose.playerId ?? "").trim().toUpperCase();
  const room = rooms.get(roomId);
  const player = room?.players.get(playerId);
  if (!room || !player || !player.udp || player.udp.sessionId !== pose.sessionId || player.udp.address !== rinfo.address || player.udp.port !== rinfo.port) return;
  player.udp.lastSeen = Date.now();
  if (pose.type === "phone-leave") {
    closePlayer(room, playerId, "phone-left");
    return;
  }
  if (pose.type === "calibrate") {
    const calibrationId = Number(pose.calibrationId) || 0;
    if (!Number.isSafeInteger(calibrationId) || calibrationId < player.udp.calibrationId) return;
    if (calibrationId === 0 || calibrationId > player.udp.calibrationId) {
      player.udp.calibrationId = calibrationId;
      phonePoseLastAt.delete(`${roomId}:${playerId}`);
      sendToUnity({ type: "calibrate", roomId, playerId, calibrationId, streamId: player.udp.streamId });
    }
    sendPhoneUdp({ type: "calibration-response", calibrationId, sessionId: pose.sessionId }, rinfo.address, rinfo.port);
    return;
  }
  if (pose.type !== "ar-pose" || !pose.posePosition || !pose.poseRotation) return;
  if (![pose.posePosition.x, pose.posePosition.y, pose.posePosition.z, pose.poseRotation.x, pose.poseRotation.y, pose.poseRotation.z, pose.poseRotation.w].every((value) => typeof value === "number" && Number.isFinite(value))) return;
  if (!Number.isSafeInteger(pose.seq) || pose.seq < 0) return;
  if (Math.hypot(pose.poseRotation.x, pose.poseRotation.y, pose.poseRotation.z, pose.poseRotation.w) < 1e-6) return;
  const calibrationId = Number(pose.calibrationId) || 0;
  if (!Number.isSafeInteger(calibrationId) || calibrationId < player.udp.calibrationId) return;
  if (calibrationId > player.udp.calibrationId) {
    // Pose packets carry the epoch too, so a dropped calibration datagram is recoverable.
    player.udp.calibrationId = calibrationId;
    phonePoseLastAt.delete(`${roomId}:${playerId}`);
  }
  const now = Date.now();
  const key = `${roomId}:${playerId}`;
  const previous = phonePoseLastAt.get(key) ?? 0;
  if (now - previous < 1000 / maxMotionPacketsPerSecond) return;
  phonePoseLastAt.set(key, now);
  sendToUnity({
    type: "ar-pose",
    roomId,
    playerId,
    streamId: player.udp.streamId,
    calibrationId,
    sampleTime: finiteNumber(pose.sampleTime),
    trackingRevision: Number.isSafeInteger(pose.trackingRevision) ? pose.trackingRevision : 0,
    notTrackingReason: String(pose.notTrackingReason ?? "").slice(0, 64),
    rawCameraPosition: diagnosticVector(pose.rawCameraPosition),
    rawCameraRotation: diagnosticVector(pose.rawCameraRotation, true),
    cameraDisplacement: diagnosticVector(pose.cameraDisplacement),
    phoneFps: finiteNumber(pose.phoneFps),
    cameraFps: finiteNumber(pose.cameraFps),
    sendFps: finiteNumber(pose.sendFps),
    seq: Number(pose.seq) || 0,
    clientTimestamp: Number(pose.clientTimestamp) || now,
    posePosition: {
      x: Number(pose.posePosition.x) || 0,
      y: Number(pose.posePosition.y) || 0,
      z: Number(pose.posePosition.z) || 0
    },
    poseRotation: {
      x: Number(pose.poseRotation.x) || 0,
      y: Number(pose.poseRotation.y) || 0,
      z: Number(pose.poseRotation.z) || 0,
      w: Number.isFinite(Number(pose.poseRotation.w)) ? Number(pose.poseRotation.w) : 1
    },
    trackingState: String(pose.trackingState ?? "unknown").slice(0, 64)
  });
}

phonePoseUdp.on("message", (message, rinfo) => {
  if (isShuttingDown || message.length > 4096) return;
  if (handlePhoneDiscovery(message, rinfo)) return;
  forwardPhonePose(message, rinfo);
});
phonePoseUdp.on("error", (error) => console.error(`Phone pose UDP error: ${error.message}`));

function roomSnapshot(room) {
  return {
    type: "room-status",
    roomId: room.code,
    players: ["P1", "P2"].map((playerId) => ({
      playerId,
      connected: room.players.has(playerId)
    }))
  };
}

function broadcastRoomStatus(room) {
  const payload = roomSnapshot(room);
  for (const host of room.hosts) sendJson(host, payload);
}

function controllerUrl(roomCode, request) {
  return `${publicOrigin(request)}/controller.html?room=${encodeURIComponent(roomCode)}`;
}

function networkOrigins(request) {
  const protocol = usingHttps ? "https" : "http";
  return localAddresses().map((entry) => `${protocol}://${entry.address}:${httpPort}`);
}

function closePlayer(room, playerId, reason = "disconnected") {
  const player = room.players.get(playerId);
  if (!player) return;
  room.players.delete(playerId);
  phonePoseLastAt.delete(`${room.code}:${playerId}`);
  sendToUnity({ type: "player-status", roomId: room.code, playerId, connected: false, reason });
  broadcastRoomStatus(room);
}

function assignPlayer(room, socket) {
  for (const playerId of ["P1", "P2"]) {
    if (!room.players.has(playerId)) {
      room.players.set(playerId, { socket, lastMotionAt: 0, lastCastAt: 0 });
      socket.controller = { roomCode: room.code, playerId };
      sendToUnity({ type: "player-status", roomId: room.code, playerId, connected: true });
      broadcastRoomStatus(room);
      return playerId;
    }
  }
  return null;
}

function serveStatic(request, response) {
  const requestedPath = request.url?.split("?")[0] ?? "/";
  const route = requestedPath === "/" ? "/host.html" : requestedPath;
  const resolved = path.resolve(publicDirectory, `.${route}`);
  if (!resolved.startsWith(publicDirectory) || !fs.existsSync(resolved) || fs.statSync(resolved).isDirectory()) {
    response.writeHead(404, { "content-type": "text/plain; charset=utf-8" });
    response.end("Not found");
    return;
  }
  const types = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css; charset=utf-8" };
  response.writeHead(200, { "content-type": types[path.extname(resolved)] ?? "application/octet-stream", "cache-control": "no-store" });
  fs.createReadStream(resolved).pipe(response);
}

async function handleHttp(request, response) {
  if (request.url?.startsWith("/qr")) {
    const url = new URL(request.url, publicOrigin(request));
    const payload = url.searchParams.get("url");
    if (!payload || payload.length > 512) {
      response.writeHead(400).end("Missing or invalid url");
      return;
    }
    const svg = await QRCode.toString(payload, { type: "svg", margin: 1, errorCorrectionLevel: "M" });
    response.writeHead(200, { "content-type": "image/svg+xml", "cache-control": "no-store" }).end(svg);
    return;
  }
  serveStatic(request, response);
}

const certificatePath = process.env.HTTPS_CERT;
const keyPath = process.env.HTTPS_KEY;
const pfxPath = process.env.HTTPS_PFX;
const pfxPassword = process.env.HTTPS_PFX_PASSWORD;
const usingHttps = Boolean((certificatePath && keyPath) || pfxPath);
const server = usingHttps
  ? https.createServer(
      pfxPath
        ? { pfx: fs.readFileSync(pfxPath), passphrase: pfxPassword }
        : { cert: fs.readFileSync(certificatePath), key: fs.readFileSync(keyPath) },
      handleHttp
    )
  : http.createServer(handleHttp);

const wss = new WebSocketServer({ server, path: "/ws", maxPayload: 2048 });

// Keep port/configuration mistakes readable instead of producing an unhandled
// WebSocketServer error. On Windows, an earlier `node --watch` child is the
// most common cause of EADDRINUSE during development.
server.on("error", (error) => {
  if (error.code === "EADDRINUSE") {
    console.error(`Port ${httpPort} is already in use. Stop the existing gateway or choose another port, e.g. $env:PORT=8084`);
  } else {
    console.error("Gateway server error:", error);
  }
  process.exitCode = 1;
});
wss.on("error", (error) => {
  if (error.code !== "EADDRINUSE") console.error("WebSocket server error:", error);
});

wss.on("connection", (socket, request) => {
  socket.isAlive = true;
  socket.on("pong", () => { socket.isAlive = true; });

  socket.on("message", (raw) => {
    let message;
    try {
      message = JSON.parse(raw.toString());
    } catch {
      sendJson(socket, { type: "error", code: "invalid-json" });
      return;
    }

    if (message.type === "create-room") {
      // Adopt the hostless discovery room when the web host opens afterwards.
      const activeRoom = activeRoomCode && rooms.get(activeRoomCode);
      const room = activeRoom && activeRoom.hosts.size === 0 ? activeRoom : createRoom();
      const code = room.code;
      socket.hostedRoomCode = code;
      room.hosts.add(socket);
      const url = controllerUrl(code, request);
      sendJson(socket, {
        type: "room-created",
        roomId: code,
        controllerUrl: url,
        networkAddresses: networkOrigins(request),
        active: code === activeRoomCode
      });
      broadcastRoomStatus(room);
      return;
    }

    if (message.type === "join-controller") {
      const code = String(message.roomId ?? "").trim().toUpperCase();
      const room = rooms.get(code);
      if (!room) {
        sendJson(socket, { type: "error", code: "unknown-room" });
        return;
      }
      const playerId = assignPlayer(room, socket);
      if (!playerId) {
        sendJson(socket, { type: "error", code: "room-full" });
        return;
      }
      sendJson(socket, { type: "controller-welcome", roomId: code, playerId });
      return;
    }

    const controller = socket.controller;
    if (!controller) {
      sendJson(socket, { type: "error", code: "join-required" });
      return;
    }
    const room = rooms.get(controller.roomCode);
    const player = room?.players.get(controller.playerId);
    if (!room || !player || player.socket !== socket) return;

    if (message.type === "motion") {
      const now = Date.now();
      if (now - player.lastMotionAt < 1000 / maxMotionPacketsPerSecond) return;
      player.lastMotionAt = now;
      sendToUnity({
        type: "motion",
        roomId: room.code,
        playerId: controller.playerId,
        seq: Number(message.seq) || 0,
        clientTimestamp: Number(message.timestamp) || 0,
        alpha: Number(message.alpha) || 0,
        beta: Number(message.beta) || 0,
        gamma: Number(message.gamma) || 0,
        screenAngle: Number(message.screenAngle) || 0,
        rotationRate: {
          alpha: Number(message.rotationRate?.alpha) || 0,
          beta: Number(message.rotationRate?.beta) || 0,
          gamma: Number(message.rotationRate?.gamma) || 0
        },
        acceleration: {
          x: Number(message.acceleration?.x) || 0,
          y: Number(message.acceleration?.y) || 0,
          z: Number(message.acceleration?.z) || 0,
          available: Boolean(message.acceleration?.available)
        },
        accelerationIncludingGravity: {
          x: Number(message.accelerationIncludingGravity?.x) || 0,
          y: Number(message.accelerationIncludingGravity?.y) || 0,
          z: Number(message.accelerationIncludingGravity?.z) || 0
        }
      });
      return;
    }

    if (message.type === "cast") {
      const now = Date.now();
      if (now - player.lastCastAt < 80) return;
      player.lastCastAt = now;
      sendToUnity({
        type: "cast",
        roomId: room.code,
        playerId: controller.playerId,
        eventId: Number(message.eventId) || now,
        clientTimestamp: Number(message.timestamp) || now
      });
      return;
    }

    if (message.type === "calibrate") {
      sendToUnity({ type: "calibrate", roomId: room.code, playerId: controller.playerId });
    }
  });

  socket.on("close", () => {
    if (socket.controller) {
      const room = rooms.get(socket.controller.roomCode);
      if (room) closePlayer(room, socket.controller.playerId);
    }
    if (socket.hostedRoomCode) rooms.get(socket.hostedRoomCode)?.hosts.delete(socket);
  });
});

const heartbeat = setInterval(() => {
  for (const socket of wss.clients) {
    if (!socket.isAlive) socket.terminate();
    else { socket.isAlive = false; socket.ping(); }
  }
}, 15000);

const udpLeaseSweep = setInterval(() => {
  const cutoff = Date.now() - udpLeaseTimeoutMs;
  for (const room of rooms.values()) {
    for (const [playerId, player] of room.players) {
      if (player.udp && !player.socket && player.udp.lastSeen < cutoff) closePlayer(room, playerId, "udp-timeout");
    }
  }
}, 5000);

server.listen(httpPort, "0.0.0.0", () => {
  const protocol = usingHttps ? "https" : "http";
  console.log(`Gateway: ${protocol}://${localAddress()}:${httpPort}`);
  const addresses = localAddresses();
  if (addresses.length > 1) console.log(`Other interfaces: ${addresses.map((entry) => `${entry.interfaceName}=${entry.address}`).join(", ")}`);
  if (!process.env.HOST_IP) console.log("If the QR address is not reachable from the phone, restart with HOST_IP=<computer LAN IPv4>.");
  console.log(`Unity UDP target: ${unityUdpHost}:${unityUdpPort}`);
  console.log(`Android AR pose UDP input: 0.0.0.0:${phonePoseUdpPort}`);
  console.log("Android app: automatic LAN discovery and P1/P2 assignment on the phone pose UDP port.");
  console.log("A room is created automatically when discovered. The web host page is optional for Android controllers.");
});

phonePoseUdp.bind(phonePoseUdpPort, "0.0.0.0", () => {
  console.log(`Phone pose UDP listener started on 0.0.0.0:${phonePoseUdpPort}`);
});

function closeServer() {
  return new Promise((resolve) => {
    // close() throws when listen() has not completed (for example, after an
    // EADDRINUSE startup failure). In that case there is no port owned by us.
    try {
      server.close(() => resolve());
    } catch {
      resolve();
    }
  });
}

async function shutdown(signal) {
  if (isShuttingDown) return;
  isShuttingDown = true;
  if (parentWatchdog) clearInterval(parentWatchdog);
  clearInterval(heartbeat);
  clearInterval(udpLeaseSweep);
  console.log(`\n${signal} received. Closing gateway connections and releasing ports...`);

  // Terminate WebSocket clients first; otherwise server.close() waits for
  // their active connections before it can release the HTTP listening port.
  for (const socket of wss.clients) socket.terminate();
  try { wss.close(); } catch { /* The server may not have started. */ }
  try { udp.close(); } catch { /* UDP may already be closed. */ }
  try { phonePoseUdp.close(); } catch { /* UDP may already be closed. */ }
  await closeServer();
  console.log("Gateway stopped. Its HTTP/WebSocket and UDP ports are released.");
}
process.once("SIGINT", () => { void shutdown("Ctrl+C (SIGINT)"); });
process.once("SIGTERM", () => { void shutdown("SIGTERM"); });

// On Windows, Ctrl+C sent to `npm.cmd` can occasionally terminate npm while
// leaving its Node child alive. When launched through an npm lifecycle script,
// watch that parent and perform the same cleanup if it disappears. Direct
// `node server.mjs` launches are intentionally not watched because their shell
// (PowerShell/cmd) is expected to remain alive after Ctrl+C.
if (process.env.npm_lifecycle_event) {
  const parentPid = process.ppid;
  parentWatchdog = setInterval(() => {
    if (isShuttingDown || !parentPid || parentPid === process.pid) return;
    try { process.kill(parentPid, 0); }
    catch { void shutdown(`parent process ${parentPid} exited`); }
  }, 2000);
}
