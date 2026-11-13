// 魔杖手柄端逻辑：零界面操作。
// - 打开即自动加入房间、自动启用体感（Android）、自动校准；
// - 唯一按键「释放」发送 cast 事件（iOS 上首次按压同时触发传感器授权手势）。
const roomId = new URLSearchParams(location.search).get("room")?.toUpperCase();
const status = document.querySelector("#status");
const castButton = document.querySelector("#cast");

let playerId = null;
let enabled = false;
let sequence = 0;
let sensorEventCount = 0;
let lastOrientation = { alpha: 0, beta: 0, gamma: 0 };
let lastRotationRate = { alpha: 0, beta: 0, gamma: 0 };
let lastAcceleration = { x: 0, y: 0, z: 0, available: false };
let lastAccelerationIncludingGravity = { x: 0, y: 0, z: 0 };
let gravityEstimate = { x: 0, y: 0, z: 0 };
const isWechat = /MicroMessenger/i.test(navigator.userAgent);
const isAppleMobile = /iPhone|iPad|iPod/i.test(navigator.userAgent);
const isSecureRequired = location.protocol !== "https:" && location.hostname !== "localhost" && location.hostname !== "127.0.0.1";

function showStatus(text) {
  if (!text) { status.hidden = true; return; }
  status.textContent = text;
  status.hidden = false;
}

if (!roomId) showStatus("缺少房间码，请从电脑端扫码或链接打开。");
else if (isWechat) showStatus("请在浏览器中打开：点击右上角菜单 → 在浏览器打开。");
else if (isSecureRequired) showStatus("当前非安全上下文，请使用 HTTPS 网关地址。");

const socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
socket.addEventListener("open", () => {
  if (roomId) socket.send(JSON.stringify({ type: "join-controller", roomId }));
});
socket.addEventListener("close", () => {
  enabled = false;
  showStatus("已与电脑断开。");
});
socket.addEventListener("message", ({ data }) => {
  const message = JSON.parse(data);
  if (message.type === "controller-welcome") {
    playerId = message.playerId;
    // 非 iOS 可自动启用体感，无需任何点击
    if (!isAppleMobile) enableSensors();
  } else if (message.type === "error") {
    showStatus(({ "unknown-room": "房间码不存在。", "room-full": "当前模式的玩家位置已满。" })[message.code] ?? "连接失败。");
  }
});

// 申请体感权限（iOS 需用户手势，由「释放」键的首次按压触发）
async function requestSensorPermission() {
  if (isAppleMobile && typeof DeviceMotionEvent !== "undefined" && typeof DeviceMotionEvent.requestPermission === "function") {
    const motion = await DeviceMotionEvent.requestPermission();
    const orientation = await DeviceOrientationEvent.requestPermission();
    if (motion !== "granted" || orientation !== "granted") throw new Error("permission-denied");
  }
}

function enableSensors() {
  if (enabled) return;
  if (!("DeviceOrientationEvent" in window) || !("DeviceMotionEvent" in window)) {
    showStatus("此浏览器无体感传感器，请使用 Android Chrome。");
    return;
  }
  enabled = true;
  // 连接 + 体感就绪后自动以当前姿势校准
  setTimeout(() => {
    if (enabled && playerId && socket.readyState === WebSocket.OPEN) {
      socket.send(JSON.stringify({ type: "calibrate" }));
    }
  }, 2500);
}

// —— 唯一按键：释放 ——
function onPress() {
  navigator.vibrate?.(20);
  // iOS 首次按压：先触发体感授权手势，再启用
  if (!enabled) {
    requestSensorPermission()
      .then(() => { enableSensors(); })
      .catch(() => showStatus("未获得传感器权限，请在浏览器设置中允许。"));
    return;
  }
  if (playerId && socket.readyState === WebSocket.OPEN) {
    socket.send(JSON.stringify({ type: "cast", pressed: true }));
  }
}
function onRelease() {
  if (enabled && playerId && socket.readyState === WebSocket.OPEN) {
    socket.send(JSON.stringify({ type: "cast", pressed: false }));
  }
}
castButton.addEventListener("pointerdown", (e) => { e.preventDefault(); onPress(); });
castButton.addEventListener("pointerup", (e) => { e.preventDefault(); onRelease(); });
castButton.addEventListener("pointercancel", onRelease);
castButton.addEventListener("contextmenu", (e) => e.preventDefault());

// —— 传感器采集（与表现无关，仅上报） ——
window.addEventListener("deviceorientation", (event) => {
  sensorEventCount += 1;
  lastOrientation = { alpha: event.alpha ?? 0, beta: event.beta ?? 0, gamma: event.gamma ?? 0 };
}, true);
window.addEventListener("devicemotion", (event) => {
  sensorEventCount += 1;
  const rate = event.rotationRate ?? {};
  lastRotationRate = { alpha: rate.alpha ?? 0, beta: rate.beta ?? 0, gamma: rate.gamma ?? 0 };
  const linear = event.acceleration;
  const withGravity = event.accelerationIncludingGravity;
  const gravitySample = { x: withGravity?.x ?? 0, y: withGravity?.y ?? 0, z: withGravity?.z ?? 0 };
  const hasLinear = linear?.x != null || linear?.y != null || linear?.z != null;
  if (!hasLinear && (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)) {
    const b = 0.08;
    gravityEstimate = {
      x: gravityEstimate.x + (gravitySample.x - gravityEstimate.x) * b,
      y: gravityEstimate.y + (gravitySample.y - gravityEstimate.y) * b,
      z: gravityEstimate.z + (gravitySample.z - gravityEstimate.z) * b
    };
  }
  lastAcceleration = {
    x: hasLinear ? (linear.x ?? 0) : gravitySample.x - gravityEstimate.x,
    y: hasLinear ? (linear.y ?? 0) : gravitySample.y - gravityEstimate.y,
    z: hasLinear ? (linear.z ?? 0) : gravitySample.z - gravityEstimate.z,
    available: hasLinear || (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)
  };
  lastAccelerationIncludingGravity = { x: withGravity?.x ?? 0, y: withGravity?.y ?? 0, z: withGravity?.z ?? 0 };
}, true);

setInterval(() => {
  if (!enabled || !playerId || socket.readyState !== WebSocket.OPEN) return;
  socket.send(JSON.stringify({
    type: "motion",
    seq: ++sequence,
    timestamp: Date.now(),
    ...lastOrientation,
    rotationRate: lastRotationRate,
    acceleration: lastAcceleration,
    accelerationIncludingGravity: lastAccelerationIncludingGravity,
    screenAngle: screen.orientation?.angle ?? window.orientation ?? 0
  }));
}, 1000 / 60);
