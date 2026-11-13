// Integration against the real built Unity player, without screenshots.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import net from "node:net";
import dgram from "node:dgram";
import { fileURLToPath } from "node:url";
import WebSocket from "ws";
import { BattleLauncher } from "./battle-launcher.mjs";

const root = fileURLToPath(new URL(".", import.meta.url));
const delay = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const reserve = net.createServer(); reserve.listen(0, "127.0.0.1"); await once(reserve, "listening");
const port = reserve.address().port; await new Promise((resolve) => reserve.close(resolve));
const udp = dgram.createSocket("udp4"); udp.bind(0, "127.0.0.1"); await once(udp, "listening");
const udpPort = udp.address().port; udp.close();
const processUnderTest = spawn(process.execPath, ["server.mjs"], { cwd: root, windowsHide: true,
  env: { ...process.env, PORT: String(port), UNITY_UDP_PORT: String(udpPort), PVE_HEADLESS_TEST: "1", HTTPS_CERT: "", HTTPS_KEY: "", HTTPS_PFX: "" }, stdio: ["ignore", "pipe", "pipe"] });
let serverOutput = "";
processUnderTest.stdout.on("data", (data) => serverOutput += data);
processUnderTest.stderr.on("data", (data) => serverOutput += data);
const clients = [];

async function connect(origin) {
  const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, origin ? { origin } : {});
  const messages = [];
  ws.on("message", (raw) => messages.push(JSON.parse(raw)));
  await once(ws, "open"); clients.push(ws);
  return {
    ws, messages,
    send(data) { const after = messages.length; ws.send(JSON.stringify(data)); return after; },
    async wait(predicate, after = 0, timeout = 90000) {
      const deadline = Date.now() + timeout;
      while (Date.now() < deadline) {
        const found = messages.slice(after).find(predicate);
        if (found) return found;
        await delay(60);
      }
      throw new Error("Timed out waiting for message; recent events: " + JSON.stringify(messages.slice(-3)));
    }
  };
}

let host;
try {
  for (let i = 0; i < 100 && !serverOutput.includes("Gateway:"); i++) await delay(100);
  assert.match(serverOutput, /Gateway:/);
  // Missing executable yields a recoverable error, not a hanging process.
  const missing = new BattleLauncher({ executable: "missing-battle.exe" });
  try { await assert.rejects(missing.start({ mode: "single", sceneId: "GreatHall", roomId: "TEST" }), /build:battle/); }
  finally { missing.close(); }
  const hostile = await connect("https://unrelated.example");
  hostile.send({ type: "create-room", mode: "single" });
  const hostileRoom = await hostile.wait((m) => m.type === "room-created");
  assert.equal(hostileRoom.canLaunch, false);
  hostile.send({ type: "start-battle" });
  await hostile.wait((m) => m.type === "battle-error", 0, 3000);
  hostile.ws.close();

  const cancelled = await connect();
  cancelled.send({ type: "create-room", mode: "single" });
  await cancelled.wait((m) => m.type === "room-created");
  cancelled.send({ type: "start-battle", sceneId: "GreatHall" });
  cancelled.send({ type: "stop-battle" });
  await cancelled.wait((m) => m.type === "battle-ended", 0, 15000);
  cancelled.ws.close();
  console.log("PASS immediate cancellation during startup");

  host = await connect();
  host.send({ type: "create-room", mode: "single" });
  const room = await host.wait((m) => m.type === "room-created");
  assert.equal(room.mode, "single"); assert.equal(room.canLaunch, true);
  const launch = { type: "start-battle", sceneId: "GreatHall", songId: "Hedwig's Theme" };
  host.send(launch); host.send(launch);
  const running = await host.wait((m) => m.type === "battle-status" && m.ready && m.activeCameras === 1);
  assert.equal(running.mode, "single"); assert.equal(running.sceneId, "GreatHall");
  assert.equal(new Set(host.messages.filter((m) => m.type === "battle-status").map((m) => m.pid)).size, 1);
  console.log("PASS single-player launch and duplicate-click reuse");

  const phone1 = await connect(); phone1.send({ type: "join-controller", roomId: room.roomId });
  assert.equal((await phone1.wait((m) => m.type === "controller-welcome")).playerId, "P1");
  const phone2 = await connect(); phone2.send({ type: "join-controller", roomId: room.roomId });
  assert.equal((await phone2.wait((m) => m.type === "error", 0, 3000)).code, "room-full");
  let mark = host.messages.length;
  phone1.send({ type: "motion", seq: 1, alpha: 12, beta: 20, gamma: 3 });
  phone1.send({ type: "cast", pressed: true });
  await host.wait((m) => m.type === "battle-status" && m.hitCount >= 1 && m.playerCount === 1, mark);
  console.log("PASS phone motion/connection and cast-to-hit");
  mark = host.send({ type: "battle-command", action: "mode", value: "dual" });
  await host.wait((m) => m.type === "battle-status" && m.mode === "dual" && m.activeCameras === 2, mark);
  phone2.send({ type: "join-controller", roomId: room.roomId });
  assert.equal((await phone2.wait((m) => m.type === "controller-welcome")).playerId, "P2");
  const hitsBeforeP2 = host.messages.filter((m) => m.type === "battle-status").at(-1).hitCount;
  mark = host.messages.length;
  phone2.send({ type: "cast", pressed: true });
  await host.wait((m) => m.type === "battle-status" && m.hitCount > hitsBeforeP2, mark);
  console.log("PASS P2 cast and aggregate hit reporting");
  for (const sceneId of ["ForbiddenForest", "Chamber", "BattleBridge", "GreatHall"]) {
    mark = host.send({ type: "battle-command", action: "scene", value: sceneId });
    const state = await host.wait((m) => m.type === "battle-status" && m.status === "running" && m.sceneId === sceneId, mark);
    assert.equal(state.mode, "dual"); assert.equal(state.activeCameras, 2); assert.equal(state.damaged, false); assert.equal(state.pid, running.pid);
  }
  console.log("PASS four-scene switching with mode/session preserved");
  mark = host.send({ type: "battle-command", action: "form", value: "damaged" });
  await host.wait((m) => m.type === "battle-status" && m.damaged, mark);
  mark = host.send({ type: "battle-command", action: "attack", value: "fire" });
  await host.wait((m) => m.type === "battle-status" && m.hitCount >= 6 && m.damaged, mark);
  console.log("PASS damaged-form and fire effects in standalone build");

  host.ws.close();
  const resumed = await connect(); host = resumed;
  host.send({ type: "create-room", mode: "single" });
  assert.equal((await host.wait((m) => m.type === "room-created")).roomId, room.roomId);
  assert.equal((await host.wait((m) => m.type === "battle-status")).pid, running.pid);
  mark = host.send({ type: "stop-battle" });
  await host.wait((m) => m.type === "battle-ended" && !m.error, mark);
  await delay(250);
  assert.equal(phone1.ws.readyState, WebSocket.CLOSED);
  console.log("PASS browser reconnection, return-to-menu and controller cleanup");

  host.send({ type: "create-room", mode: "dual" });
  const nextRoom = await host.wait((m) => m.type === "room-created" && m.roomId !== room.roomId);
  mark = host.send({ type: "start-battle", sceneId: "Chamber" });
  const nextRun = await host.wait((m) => m.type === "battle-status" && m.status === "running" && m.sceneId === "Chamber", mark);
  assert.equal(nextRun.activeCameras, 2); assert.equal(nextRun.roomId, nextRoom.roomId);
  mark = host.send({ type: "stop-battle" });
  await host.wait((m) => m.type === "battle-ended", mark);
  console.log("ALL_BATTLE_INTEGRATION_TESTS_PASSED");
} finally {
  if (host?.ws.readyState === WebSocket.OPEN) { host.send({ type: "stop-battle" }); await delay(800); }
  for (const client of clients) client.close();
  processUnderTest.kill("SIGTERM");
}
