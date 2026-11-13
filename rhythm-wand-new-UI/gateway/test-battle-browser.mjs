// Headless Edge + real gateway/player. Uses CDP through the existing ws package.
import assert from "node:assert/strict";
import fs from "node:fs/promises";
import path from "node:path";
import net from "node:net";
import dgram from "node:dgram";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { fileURLToPath } from "node:url";
import WebSocket from "ws";
const cwd = fileURLToPath(new URL(".", import.meta.url));
const delay = (ms) => new Promise((r) => setTimeout(r, ms));
const listener = net.createServer(); listener.listen(0, "127.0.0.1"); await once(listener, "listening");
const port = listener.address().port; await new Promise((r) => listener.close(r));
const reserveUdp = dgram.createSocket("udp4"); reserveUdp.bind(0, "127.0.0.1"); await once(reserveUdp, "listening");
const udpPort = reserveUdp.address().port; reserveUdp.close();
const server = spawn(process.execPath, ["server.mjs"], { cwd, windowsHide: true, stdio: "ignore",
  env: { ...process.env, PORT: String(port), UNITY_UDP_PORT: String(udpPort), PVE_HEADLESS_TEST: "1", HTTPS_CERT: "", HTTPS_KEY: "", HTTPS_PFX: "" } });
const profile = path.join(cwd, ".battle-test", "edge-" + Date.now()); await fs.mkdir(profile, { recursive: true });
const edge = spawn(process.env.EDGE_PATH ?? "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
  ["--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--remote-debugging-port=0", "--user-data-dir=" + profile, "about:blank"],
  { windowsHide: true, stdio: "ignore" });
let ws, session, id = 0;
const pending = new Map(), errors = [];
function call(method, params = {}, withSession = true) {
  return new Promise((resolve, reject) => {
    const key = ++id;
    const timer = setTimeout(() => { pending.delete(key); reject(new Error("CDP timeout: " + method)); }, 20000);
    pending.set(key, { resolve: (v) => { clearTimeout(timer); resolve(v); }, reject });
    ws.send(JSON.stringify({ id: key, method, params, ...(withSession && session ? { sessionId: session } : {}) }));
  });
}
async function evaluate(expression) { const result = await call("Runtime.evaluate", { expression, returnByValue: true, awaitPromise: true }); if (result.exceptionDetails) throw new Error(JSON.stringify(result.exceptionDetails)); return result.result.value; }
async function wait(expression, timeout = 90000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) { if (await evaluate(expression)) return; await delay(150); }
  throw new Error("Browser timeout: " + expression + " | " + await evaluate("document.getElementById('status')?.textContent") + " | JS errors: " + errors.join(", "));
}
async function click(selector) {
  await evaluate(`new Promise(resolve => { document.querySelector(${JSON.stringify(selector)}).scrollIntoView({block:'center',behavior:'instant'}); requestAnimationFrame(()=>requestAnimationFrame(resolve)); })`);
  const point = await evaluate(`(() => { const e=document.querySelector(${JSON.stringify(selector)}); const r=e.getBoundingClientRect(); return {x:r.x+r.width/2,y:r.y+r.height/2}; })()`);
  assert.ok(await evaluate(`document.elementFromPoint(${point.x},${point.y})?.closest(${JSON.stringify(selector)}) != null`), "Button obscured: " + selector);
  await call("Input.dispatchMouseEvent", { type: "mouseMoved", ...point });
  await call("Input.dispatchMouseEvent", { type: "mousePressed", ...point, button: "left", clickCount: 1 });
  await call("Input.dispatchMouseEvent", { type: "mouseReleased", ...point, button: "left", clickCount: 1 });
}
try {
  let debugging;
  for (let i = 0; i < 100; i++) { try { debugging = (await fs.readFile(path.join(profile, "DevToolsActivePort"), "utf8")).trim().split(/\r?\n/); break; } catch { await delay(100); } }
  assert.ok(debugging, "Edge remote debugging did not start");
  ws = new WebSocket(`ws://127.0.0.1:${debugging[0]}${debugging[1]}`); await once(ws, "open");
  ws.on("message", (raw) => {
    const message = JSON.parse(raw);
    if (message.id && pending.has(message.id)) { const item = pending.get(message.id); pending.delete(message.id); message.error ? item.reject(new Error(message.error.message)) : item.resolve(message.result); }
    if (message.method === "Runtime.exceptionThrown") errors.push(message.params.exceptionDetails.text);
  });
  const target = await call("Target.createTarget", { url: "about:blank" }, false);
  session = (await call("Target.attachToTarget", { targetId: target.targetId, flatten: true }, false)).sessionId;
  await call("Page.enable"); await call("Runtime.enable");
  await call("Emulation.setDeviceMetricsOverride", { width: 1440, height: 1000, deviceScaleFactor: 1, mobile: false });
  await call("Page.addScriptToEvaluateOnNewDocument", { source: "window.battleEvents=[]; const NativeWS=window.WebSocket; window.WebSocket=class extends NativeWS { constructor(...args){super(...args);this.addEventListener('message', e=>window.battleEvents.push(JSON.parse(e.data)));} };" });
  await call("Page.addScriptToEvaluateOnNewDocument", { source: "const createGain=AudioContext.prototype.createGain; AudioContext.prototype.createGain=function(){const gain=createGain.call(this);window.previewGain=gain;return gain;};" });
  await call("Page.navigate", { url: `http://127.0.0.1:${port}` });
  await wait("document.querySelector('[data-action=solo]') && !document.querySelector('[data-action=solo]').disabled");
  await wait("document.querySelectorAll('.record-card').length === 3");
  assert.equal(await evaluate("document.querySelectorAll('#menu .menu-btn').length"), 2);
  await click('[data-action="solo"]'); await wait("!document.getElementById('library').hidden");
  assert.deepEqual(await evaluate("window.battleEvents"), [], "Mode choice must not create a room or launch Unity");
  await click("#library-back"); await wait("!document.getElementById('menu').hidden");
  assert.deepEqual(await evaluate("window.battleEvents"), [], "Cancelling song selection must not launch Unity");
  await click('[data-action="coop"]'); await wait("!document.getElementById('library').hidden");
  await call("Input.dispatchKeyEvent", { type: "keyDown", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
  await call("Input.dispatchKeyEvent", { type: "keyUp", key: "Escape", code: "Escape", windowsVirtualKeyCode: 27 });
  await wait("!document.getElementById('menu').hidden");
  await click('[data-action="solo"]');
  await wait("!document.getElementById('library').hidden");
  assert.match(await evaluate("document.getElementById('library-mode').textContent"), /单人/);
  await wait("!document.getElementById('song-audio').paused && document.getElementById('song-audio').currentTime > 0 && window.previewGain.context.state === 'running'");
  const soloSong = await evaluate("document.getElementById('song-title').textContent");
  await click("#select-song"); await wait("!document.getElementById('room').hidden && document.getElementById('library').hidden");
  await delay(250);
  const fadingGain = await evaluate("window.previewGain.gain.value");
  assert.ok(fadingGain > 0 && fadingGain < 1, "Preview must fade rather than stop abruptly");
  await wait("document.getElementById('song-audio').paused && window.previewGain.gain.value === 0", 2500);
  await evaluate("document.getElementById('select-song').click()"); // queued duplicate confirmation
  await wait("window.battleEvents.some(m=>m.type==='battle-status' && m.ready && m.mode==='single' && m.activeCameras===1)");
  assert.equal(await evaluate("document.getElementById('P2').hidden"), true);
  assert.equal(await evaluate("window.battleEvents.find(m=>m.type==='battle-status' && m.ready).songId"), soloSong);
  assert.equal(await evaluate("window.battleEvents.filter(m=>m.type==='room-created').length"), 1);
  await click("#back"); await wait("!document.getElementById('menu').hidden");
  console.log("PASS browser solo button, selected music, native launch and return");
  assert.equal(await evaluate("document.getElementById('menu-playing')"), null);
  assert.equal(await evaluate("document.getElementById('menu-status').textContent"), "");
  assert.equal(await evaluate("document.getElementById('song-audio').paused"), true);
  await evaluate("window.battleEvents=[]");
  await click('[data-action="coop"]');
  await wait("!document.getElementById('library').hidden");
  assert.match(await evaluate("document.getElementById('library-mode').textContent"), /双人/);
  assert.deepEqual(await evaluate("window.battleEvents"), []);
  await click("#song-next");
  await wait("!document.getElementById('song-audio').paused && document.getElementById('song-audio').currentTime > 0");
  assert.equal(await evaluate("window.previewGain.gain.value"), 1, "Reopening song selection restores preview volume");
  const dualSong = await evaluate("document.getElementById('song-title').textContent");
  await click("#select-song"); await wait("!document.getElementById('room').hidden && document.getElementById('library').hidden");
  await wait("window.battleEvents.some(m=>m.type==='battle-status' && m.ready && m.mode==='dual' && m.activeCameras===2)");
  assert.equal(await evaluate("document.getElementById('P2').hidden"), false);
  assert.equal(await evaluate("document.getElementById('song-audio').paused"), true);
  assert.equal(await evaluate("window.battleEvents.find(m=>m.type==='battle-status' && m.ready).songId"), dualSong);
  await click("#launch-battle"); await delay(600);
  assert.equal(await evaluate("new Set(window.battleEvents.filter(m=>m.type==='battle-status').map(m=>m.pid)).size"), 1);
  await click("#back"); await wait("!document.getElementById('menu').hidden");
  assert.deepEqual(errors, []);
  console.log("PASS browser dual button, duplicate launch, return and no JS exceptions");
  console.log("ALL_BATTLE_BROWSER_TESTS_PASSED");
} finally {
  if (ws?.readyState === WebSocket.OPEN) { try { await evaluate("document.getElementById('back')?.click()"); await delay(1000); await call("Browser.close", {}, false); } catch {} ws.close(); }
  edge.kill(); server.kill("SIGTERM");
}
