import dgram from "node:dgram";
import fs from "node:fs";
import http from "node:http";
import https from "node:https";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import QRCode from "qrcode";
import { WebSocketServer, WebSocket } from "ws";
import { BattleLauncher, MODES, SCENES } from "./battle-launcher.mjs";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const publicDirectory = path.join(__dirname, "public");
const musicDirectory = path.join(__dirname, "..", "music");
const picturesDirectory = path.join(__dirname, "..", "pics");
const httpPort = Number(process.env.PORT ?? 8080);
const unityUdpHost = process.env.UNITY_UDP_HOST ?? "127.0.0.1";
const unityUdpPort = Number(process.env.UNITY_UDP_PORT ?? 5005);
const maxMotionPacketsPerSecond = 90;
const roomCodeLength = 5;

const udp = dgram.createSocket("udp4");
const rooms = new Map();
let activeRoomCode = null;
let isShuttingDown = false;
let parentWatchdog;
const battle = new BattleLauncher({ udpPort: unityUdpPort, headless: process.env.PVE_HEADLESS_TEST === "1" });
battle.on("status", (state) => {
  const room = rooms.get(state.roomId);
  if (!room) return;
  if (room.mode !== state.mode) { room.mode = state.mode; broadcastRoomStatus(room); }
  for (const host of room.hosts) sendJson(host, state);
});
battle.on("ended", (event) => {
  const room = rooms.get(event.roomId);
  if (!room) return;
  for (const host of room.hosts) sendJson(host, event);
  disposeRoom(room);
});

function disposeRoom(room) {
  for (const player of room.players.values()) { player.socket.controller = null; player.socket.close(1000, "battle-ended"); }
  for (const host of room.hosts) host.hostedRoomCode = null;
  rooms.delete(room.code);
  if (activeRoomCode === room.code) activeRoomCode = null;
}

function isLocalHost(request) {
  const address = request.socket.remoteAddress?.replace(/^::ffff:/, "");
  const local = address === "127.0.0.1" || address === "::1" || localAddresses().some((entry) => entry.address === address);
  // A remote website must not be able to launch a local executable via WS.
  if (!local) return false;
  try { return !request.headers.origin || new URL(request.headers.origin).host === request.headers.host; }
  catch { return false; }
}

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

function roomSnapshot(room) {
  return {
    type: "room-status",
    roomId: room.code,
    mode: room.mode,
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
  sendToUnity({ type: "player-status", roomId: room.code, playerId, connected: false, reason });
  broadcastRoomStatus(room);
}

function assignPlayer(room, socket) {
  for (const playerId of room.mode === "single" ? ["P1"] : ["P1", "P2"]) {
    if (!room.players.has(playerId)) {
      room.players.set(playerId, { socket, lastMotionAt: 0 });
      socket.controller = { roomCode: room.code, playerId };
      sendToUnity({ type: "player-status", roomId: room.code, playerId, connected: true });
      broadcastRoomStatus(room);
      return playerId;
    }
  }
  return null;
}

function serveStatic(request, response) {
  let requestedPath;
  try {
    requestedPath = decodeURIComponent(request.url?.split("?")[0] ?? "/");
    if (requestedPath.includes("\0")) throw new Error("Invalid path");
  } catch {
    response.writeHead(400).end("Invalid path");
    return;
  }
  const route = requestedPath === "/" ? "/host.html" : requestedPath;
  const isMusic = route.startsWith("/music/");
  const isLogo = route === "/pics/Logo.png";
  const directory = isMusic ? musicDirectory : isLogo ? picturesDirectory : publicDirectory;
  const assetRoute = isMusic ? route.slice(6) : isLogo ? "/Logo.png" : route;
  const resolved = path.resolve(directory, `.${assetRoute}`);
  const relative = path.relative(directory, resolved);
  if (relative.startsWith("..") || path.isAbsolute(relative)
      || (isMusic && ![".mp3", ".jpg"].includes(path.extname(resolved).toLowerCase()))
      || !fs.existsSync(resolved) || !fs.statSync(resolved).isFile()) {
    response.writeHead(404, { "content-type": "text/plain; charset=utf-8" });
    response.end("Not found");
    return;
  }
  const types = {
    ".html": "text/html; charset=utf-8",
    ".js": "text/javascript; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".mp4": "video/mp4",
    ".webm": "video/webm",
    ".mp3": "audio/mpeg",
    ".jpg": "image/jpeg",
    ".png": "image/png"
  };
  const size = fs.statSync(resolved).size;
  const headers = {
    "content-type": types[path.extname(resolved).toLowerCase()] ?? "application/octet-stream",
    "cache-control": "no-store",
    "accept-ranges": "bytes"
  };
  let start = 0;
  let end = size - 1;
  const range = request.headers.range;
  if (range) {
    const match = /^bytes=(\d*)-(\d*)$/.exec(range);
    if (match && (match[1] || match[2])) {
      start = match[1] ? Number(match[1]) : Math.max(0, size - Number(match[2]));
      end = match[1] && match[2] ? Math.min(Number(match[2]), size - 1) : size - 1;
    }
    if (!match || (!match[1] && !match[2]) || !Number.isSafeInteger(start)
        || !Number.isSafeInteger(end) || start > end || start >= size) {
      response.writeHead(416, { "content-range": `bytes */${size}` }).end();
      return;
    }
    headers["content-range"] = `bytes ${start}-${end}/${size}`;
  }
  headers["content-length"] = Math.max(0, end - start + 1);
  response.writeHead(range ? 206 : 200, headers);
  if (request.method === "HEAD" || size === 0) { response.end(); return; }
  const stream = fs.createReadStream(resolved, { start, end });
  stream.on("error", () => response.destroy());
  response.on("close", () => stream.destroy());
  stream.pipe(response);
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

  socket.on("message", async (raw) => {
    let message;
    try {
      message = JSON.parse(raw.toString());
    } catch {
      sendJson(socket, { type: "error", code: "invalid-json" });
      return;
    }
    if (!message || typeof message !== "object" || typeof message.type !== "string") return;

    if (message.type === "create-room") {
      if (socket.controller || socket.hostedRoomCode) return;
      const running = isLocalHost(request) ? battle.snapshot() : null;
      const resumed = running && rooms.get(running.roomId);
      const mode = MODES.includes(message.mode) ? message.mode : "dual";
      const code = makeRoomCode();
      const room = resumed || { code, mode, players: new Map(), hosts: new Set() };
      rooms.set(room.code, room);
      activeRoomCode ??= room.code;
      socket.hostedRoomCode = room.code;
      room.hosts.add(socket);
      const url = controllerUrl(room.code, request);
      sendJson(socket, {
        type: "room-created",
        roomId: room.code,
        mode: room.mode,
        canLaunch: isLocalHost(request),
        controllerUrl: url,
        networkAddresses: networkOrigins(request),
        active: code === activeRoomCode
      });
      broadcastRoomStatus(room);
      if (resumed) sendJson(socket, running);
      return;
    }

    if (["start-battle", "stop-battle", "battle-command"].includes(message.type)) {
      const room = rooms.get(socket.hostedRoomCode);
      if (!room || !room.hosts.has(socket) || !isLocalHost(request)) {
        sendJson(socket, { type: "battle-error", message: "请在运行网关的电脑上打开主菜单进入战斗。" }); return;
      }
      try {
        if (message.type === "start-battle") {
          const sceneId = message.sceneId ?? "GreatHall";
          if (!SCENES.includes(sceneId)) throw new Error("未知场景。");
          sendJson(socket, await battle.start({ roomId: room.code, mode: room.mode, sceneId, songId: message.songId }));
        } else if (message.type === "stop-battle") {
          if (battle.starting) await battle.starting.catch(() => {});
          if (battle.snapshot()?.roomId === room.code) battle.stop(room.code);
          else { sendJson(socket, { type: "battle-ended", roomId: room.code }); disposeRoom(room); }
        } else {
          if (battle.snapshot()?.roomId !== room.code) throw new Error("没有可控制的战斗会话。");
          battle.command(message.action, message.value);
        }
      } catch (error) { sendJson(socket, { type: "battle-error", message: error.message }); }
      return;
    }

    if (message.type === "join-controller") {
      if (socket.controller || socket.hostedRoomCode) return;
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
    if (room.mode === "single" && controller.playerId === "P2") return;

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

    if (message.type === "calibrate") {
      sendToUnity({ type: "calibrate", roomId: room.code, playerId: controller.playerId });
      return;
    }

    // 手机端唯一按键：释放按钮（中央咒语）。pressed=true 按下 / false 松开。
    if (message.type === "cast") {
      sendToUnity({
        type: "cast",
        roomId: room.code,
        playerId: controller.playerId,
        pressed: Boolean(message.pressed)
      });
      return;
    }
  });

  socket.on("close", () => {
    if (socket.controller) {
      const room = rooms.get(socket.controller.roomCode);
      if (room) closePlayer(room, socket.controller.playerId);
    }
    if (socket.hostedRoomCode) {
      const room = rooms.get(socket.hostedRoomCode);
      room?.hosts.delete(socket);
      // Keep a running session available for browser refresh/reconnection.
      if (room && room.hosts.size === 0 && !battle.starting && battle.snapshot()?.roomId !== room.code) disposeRoom(room);
    }
  });
});

const heartbeat = setInterval(() => {
  for (const socket of wss.clients) {
    if (!socket.isAlive) socket.terminate();
    else { socket.isAlive = false; socket.ping(); }
  }
}, 15000);

server.listen(httpPort, "0.0.0.0", () => {
  const protocol = usingHttps ? "https" : "http";
  console.log(`Gateway: ${protocol}://${localAddress()}:${httpPort}`);
  const addresses = localAddresses();
  if (addresses.length > 1) console.log(`Other interfaces: ${addresses.map((entry) => `${entry.interfaceName}=${entry.address}`).join(", ")}`);
  if (!process.env.HOST_IP) console.log("If the QR address is not reachable from the phone, restart with HOST_IP=<computer LAN IPv4>.");
  console.log(`Unity UDP target: ${unityUdpHost}:${unityUdpPort}`);
  console.log("Open the gateway URL on this computer to create a room.");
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
  battle.close();
  console.log(`\n${signal} received. Closing gateway connections and releasing ports...`);

  // Terminate WebSocket clients first; otherwise server.close() waits for
  // their active connections before it can release the HTTP listening port.
  for (const socket of wss.clients) socket.terminate();
  try { wss.close(); } catch { /* The server may not have started. */ }
  try { udp.close(); } catch { /* UDP may already be closed. */ }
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
