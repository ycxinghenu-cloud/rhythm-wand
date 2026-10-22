import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import dgram from "node:dgram";
import net from "node:net";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import test from "node:test";
import { WebSocket } from "ws";

async function waitFor(predicate, description, timeout = 4000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) {
    const result = predicate();
    if (result) return result;
    await delay(20);
  }
  throw new Error(`Timed out: ${description}`);
}
async function peer() {
  const socket = dgram.createSocket("udp4");
  const messages = [];
  socket.on("message", (bytes) => messages.push(JSON.parse(bytes.toString())));
  await new Promise((resolve) => socket.bind(0, "127.0.0.1", resolve));
  return {
    socket, messages, port: socket.address().port,
    send(payload, port) { socket.send(Buffer.from(JSON.stringify(payload)), port, "127.0.0.1"); },
    response(type, requestId) { return messages.find((m) => m.type === type && (!requestId || m.requestId === requestId)); }
  };
}

test("discovery, shared slots, authenticated pose, heartbeat, lease and port release", { timeout: 35000 }, async (t) => {
  const peers = await Promise.all(Array.from({ length: 5 }, () => peer()));
  t.after(() => { for (const p of peers) { try { p.socket.close(); } catch {} } });
  const [unity, reservation, a, b, c] = peers;
  const phonePort = reservation.port;
  await new Promise((resolve) => reservation.socket.close(resolve));
  const tcp = net.createServer();
  await new Promise((resolve) => tcp.listen(0, "127.0.0.1", resolve));
  const httpPort = tcp.address().port;
  await new Promise((resolve) => tcp.close(resolve));
  const child = spawn(process.execPath, ["server.mjs"], {
    cwd: fileURLToPath(new URL("../", import.meta.url)), windowsHide: true,
    env: { ...process.env, PORT: String(httpPort), PHONE_POSE_UDP_PORT: String(phonePort), UNITY_UDP_PORT: String(unity.port), UNITY_UDP_HOST: "127.0.0.1" },
    stdio: ["ignore", "pipe", "pipe"]
  });
  let output = "";
  child.stdout.on("data", (data) => { output += data; });
  child.stderr.on("data", (data) => { output += data; });
  t.after(async () => { if (child.exitCode === null && !child.signalCode) { child.kill(); await waitFor(() => child.exitCode !== null || child.signalCode, "gateway exit"); } });
  await waitFor(() => output.includes("Phone pose UDP listener started"), "gateway ready");

  // Invalid JSON primitives must not crash the listener.
  a.send(null, phonePort);
  a.send({ type: "discover", requestId: "d" }, phonePort);
  const discovery = await waitFor(() => a.response("discover-response", "d"), "discovery");
  assert.equal(discovery.posePort, phonePort);
  assert.equal(discovery.rooms.length, 1);
  assert.ok(discovery.gatewayName);
  const roomId = discovery.suggestedRoomId;
  a.send({ type: "discover-join", roomId, clientId: "a", requestId: "a" }, phonePort);
  const joined = await waitFor(() => a.response("join-response", "a"), "P1 join");
  assert.equal(joined.playerId, "P1");
  a.send({ type: "discover-join", roomId, clientId: "a", requestId: "retry" }, phonePort);
  assert.equal((await waitFor(() => a.response("join-response", "retry"), "retry")).sessionId, joined.sessionId);

  const host = new WebSocket(`ws://127.0.0.1:${httpPort}/ws`);
  const hostMessages = [];
  host.on("message", (bytes) => hostMessages.push(JSON.parse(bytes.toString())));
  t.after(() => host.terminate());
  await new Promise((resolve, reject) => { host.once("open", resolve); host.once("error", reject); });
  host.send(JSON.stringify({ type: "create-room" }));
  assert.equal((await waitFor(() => hostMessages.find((m) => m.type === "room-created"), "adopt room")).roomId, roomId);
  const webPhone = new WebSocket(`ws://127.0.0.1:${httpPort}/ws`);
  const webMessages = [];
  webPhone.on("message", (bytes) => webMessages.push(JSON.parse(bytes.toString())));
  t.after(() => webPhone.terminate());
  await new Promise((resolve, reject) => { webPhone.once("open", resolve); webPhone.once("error", reject); });
  webPhone.send(JSON.stringify({ type: "join-controller", roomId }));
  assert.equal((await waitFor(() => webMessages.find((m) => m.type === "controller-welcome"), "web P2")).playerId, "P2");
  b.send({ type: "discover-join", roomId, clientId: "b", requestId: "full" }, phonePort);
  assert.equal((await waitFor(() => b.response("join-error", "full"), "full room")).code, "room-full");
  webPhone.close();
  await waitFor(() => unity.messages.find((m) => m.type === "player-status" && m.playerId === "P2" && !m.connected), "release web slot");
  b.send({ type: "discover-join", roomId, clientId: "b", requestId: "b" }, phonePort);
  assert.equal((await waitFor(() => b.response("join-response", "b"), "native P2")).playerId, "P2");

  const pose = { type: "ar-pose", roomId, playerId: "P1", sessionId: joined.sessionId, seq: 1, posePosition: { x: 1, y: 2, z: 3 }, poseRotation: { x: 0, y: 0, z: 0, w: 1 }, trackingState: "SessionTracking" };
  c.send({ type: "discover-join", roomId, clientId: "a", requestId: "hijack" }, phonePort);
  assert.equal((await waitFor(() => c.response("join-error", "hijack"), "no client-id hijack")).code, "room-full");
  c.send(pose, phonePort);
  a.send({ ...pose, sessionId: "wrong", seq: 2 }, phonePort);
  a.send({ ...pose, seq: 3, posePosition: { x: "bad", y: 0, z: 0 } }, phonePort);
  a.send(pose, phonePort);
  await waitFor(() => unity.messages.find((m) => m.type === "ar-pose" && m.seq === 1), "forward valid pose");
  assert.equal(unity.messages.filter((m) => m.type === "ar-pose").length, 1);
  a.send({ type: "calibrate", roomId, playerId: "P1", sessionId: joined.sessionId }, phonePort);
  await waitFor(() => unity.messages.find((m) => m.type === "calibrate"), "calibrate");

  const control = { type: "calibrate", roomId, playerId: "P1", sessionId: joined.sessionId, calibrationId: 1 };
  a.send(control, phonePort);
  await waitFor(() => a.messages.find((m) => m.type === "calibration-response" && m.calibrationId === 1), "calibration ACK");
  const firstCalibration = await waitFor(() => unity.messages.find((m) => m.type === "calibrate" && m.calibrationId === 1), "epoch reset");
  assert.ok(firstCalibration.streamId);
  const ackCount = a.messages.filter((m) => m.type === "calibration-response" && m.calibrationId === 1).length;
  a.send(control, phonePort);
  await waitFor(() => a.messages.filter((m) => m.type === "calibration-response" && m.calibrationId === 1).length > ackCount, "retry ACK");
  assert.equal(unity.messages.filter((m) => m.type === "calibrate" && m.calibrationId === 1).length, 1, "retry must not repeatedly reset Unity");

  // A pose alone must advance the reference epoch when the control was lost.
  const diagnostics = {
    ...pose, seq: 10, calibrationId: 2, sampleTime: 12.345678,
    trackingRevision: 4, notTrackingReason: "None",
    rawCameraPosition: { x: 5, y: 6, z: 7, unused: "not forwarded" },
    rawCameraRotation: { x: 0, y: 0, z: 0, w: 1 },
    cameraDisplacement: { x: 0.02, y: -0.01, z: 0.03 },
    phoneFps: 59, cameraFps: 60, sendFps: 58
  };
  a.send(diagnostics, phonePort);
  const forwarded = await waitFor(() => unity.messages.find((m) => m.type === "ar-pose" && m.seq === 10), "pose carries new epoch");
  assert.equal(forwarded.calibrationId, 2);
  assert.equal(forwarded.streamId, firstCalibration.streamId);
  assert.equal(forwarded.sampleTime, diagnostics.sampleTime);
  assert.deepEqual(forwarded.posePosition, pose.posePosition);
  assert.deepEqual(forwarded.poseRotation, pose.poseRotation);
  assert.deepEqual(forwarded.rawCameraPosition, { x: 5, y: 6, z: 7 });
  assert.deepEqual(forwarded.cameraDisplacement, diagnostics.cameraDisplacement);
  assert.equal(forwarded.cameraFps, 60);
  assert.ok(Buffer.byteLength(JSON.stringify(forwarded)) < 2048, "fits Unity receive limit");
  a.send({ ...pose, seq: 999, calibrationId: 1 }, phonePort);
  a.send(control, phonePort);
  await delay(60);
  assert.equal(unity.messages.some((m) => m.type === "ar-pose" && m.seq === 999), false, "old reference pose is rejected");
  assert.equal(unity.messages.filter((m) => m.type === "calibrate" && m.calibrationId === 1).length, 1);
  a.send({ ...control, calibrationId: 2 }, phonePort);
  await waitFor(() => a.messages.find((m) => m.type === "calibration-response" && m.calibrationId === 2), "pose-first epoch ACK");
  assert.equal(unity.messages.some((m) => m.type === "calibrate" && m.calibrationId === 2), false);
  a.send({ ...diagnostics, seq: 11, trackingState: "Paused", trackingRevision: 5, notTrackingReason: "InsufficientFeatures" }, phonePort);
  const paused = await waitFor(() => unity.messages.find((m) => m.type === "ar-pose" && m.seq === 11), "tracking loss forwarded immediately");
  assert.equal(paused.trackingState, "Paused");
  assert.equal(paused.trackingRevision, 5);
  assert.equal(paused.notTrackingReason, "InsufficientFeatures");

  a.send({ type: "phone-heartbeat", roomId, playerId: "P1", sessionId: joined.sessionId }, phonePort);
  assert.equal((await waitFor(() => a.response("heartbeat-response"), "heartbeat")).sessionId, joined.sessionId);
  a.send({ type: "phone-leave", roomId, playerId: "P1", sessionId: joined.sessionId }, phonePort);
  await waitFor(() => unity.messages.find((m) => m.playerId === "P1" && m.reason === "phone-left"), "leave");
  await waitFor(() => unity.messages.find((m) => m.playerId === "P2" && m.reason === "udp-timeout"), "lease expiry", 22000);
  a.send({ type: "discover", requestId: "expired" }, phonePort);
  assert.equal((await waitFor(() => a.response("discover-response", "expired"), "fresh status")).rooms[0].players.some((p) => p.connected), false);

  child.kill();
  await waitFor(() => child.exitCode !== null || child.signalCode, "stop");
  const rebound = dgram.createSocket("udp4");
  await new Promise((resolve, reject) => { rebound.once("error", reject); rebound.bind(phonePort, "0.0.0.0", resolve); });
  rebound.close();
});
