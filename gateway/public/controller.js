const roomId = new URLSearchParams(location.search).get("room")?.toUpperCase();
const title = document.querySelector("#title");
const status = document.querySelector("#status");
const enableButton = document.querySelector("#enable");
const calibrateButton = document.querySelector("#calibrate");
const castButton = document.querySelector("#cast");
const orientationText = document.querySelector("#orientation");
const rotationRateText = document.querySelector("#rotation-rate");
const accelerationText = document.querySelector("#acceleration");
const fpsText = document.querySelector("#fps");
const sensorSupport = document.querySelector("#sensor-support");
let enabled = false;
let playerId = null;
let sequence = 0;
let castSequence = 0;
let sentInWindow = 0;
let sensorEventCount = 0;
let lastOrientation = { alpha: 0, beta: 0, gamma: 0 };
let lastRotationRate = { alpha: 0, beta: 0, gamma: 0 };
let lastAcceleration = { x: 0, y: 0, z: 0, available: false };
let lastAccelerationIncludingGravity = { x: 0, y: 0, z: 0 };
let gravityEstimate = { x: 0, y: 0, z: 0 };
const isWechat = /MicroMessenger/i.test(navigator.userAgent);
const isSecureRequired = location.protocol !== "https:" && location.hostname !== "localhost" && location.hostname !== "127.0.0.1";

if (!("DeviceOrientationEvent" in window) || !("DeviceMotionEvent" in window)) {
  sensorSupport.textContent = "此浏览器没有提供 DeviceOrientation/DeviceMotion。请使用 Android Chrome。";
}
if (isWechat) {
  sensorSupport.textContent = "微信内置浏览器通常不开放体感传感器，请点击右上角菜单并选择“在浏览器中打开”。";
} else if (isSecureRequired) {
  sensorSupport.textContent = "当前是局域网 HTTP，现代 Android Chrome 可能禁止体感 API；请使用 HTTPS 网关。";
}

if (!roomId) {
  title.textContent = "缺少房间码";
  status.textContent = "请使用电脑端生成的二维码或链接打开。";
}

const socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
socket.addEventListener("open", () => {
  if (roomId) socket.send(JSON.stringify({ type: "join-controller", roomId }));
});
socket.addEventListener("close", () => {
  status.textContent = "与电脑断开连接。";
  enableButton.disabled = true;
  calibrateButton.disabled = true;
  castButton.disabled = true;
});
socket.addEventListener("message", ({ data }) => {
  const message = JSON.parse(data);
  if (message.type === "controller-welcome") {
    playerId = message.playerId;
    title.textContent = `${playerId} 控制器`;
    status.textContent = "已连接。点击按钮授予手机传感器权限。";
    enableButton.disabled = false;
  }
  if (message.type === "error") {
    title.textContent = "无法加入房间";
    status.textContent = ({ "unknown-room": "房间码不存在。", "room-full": "两名玩家均已连接。" })[message.code] ?? "连接请求无效。";
  }
});

async function requestSensorPermission() {
  // requestPermission is an Apple-specific user-gesture API. Calling it on
  // Android WebViews can incorrectly return "denied" even when sensors work.
  const isAppleMobile = /iPhone|iPad|iPod/i.test(navigator.userAgent);
  if (isAppleMobile && typeof DeviceMotionEvent !== "undefined" && typeof DeviceMotionEvent.requestPermission === "function") {
    const motion = await DeviceMotionEvent.requestPermission();
    const orientation = await DeviceOrientationEvent.requestPermission();
    if (motion !== "granted" || orientation !== "granted") throw new Error("permission-denied");
  }
}

enableButton.addEventListener("click", async () => {
  try {
    if (isWechat) throw new Error("wechat-webview");
    if (!window.isSecureContext && isSecureRequired) throw new Error("insecure-context");
    await requestSensorPermission();
    if (!("DeviceOrientationEvent" in window) || !("DeviceMotionEvent" in window)) throw new Error("unsupported");
    enabled = true;
    enableButton.disabled = true;
    calibrateButton.disabled = false;
    castButton.disabled = false;
    status.textContent = "体感已启用，等待传感器数据…保持准备姿势后点击校准。";
    setTimeout(() => {
      if (enabled && sensorEventCount === 0) {
        status.textContent = "当前浏览器没有提供体感数据。请使用 Android Chrome，并通过 HTTPS 打开页面。";
      }
    }, 1800);
  } catch (error) {
    if (error.message === "wechat-webview") status.textContent = "微信内置浏览器不支持体感，请选择“在浏览器中打开”。";
    else if (error.message === "insecure-context") status.textContent = "当前页面不是安全上下文，请使用 HTTPS 网关地址重新扫码。";
    else if (error.message === "unsupported") status.textContent = "浏览器不支持体感 API，请使用 Android Chrome。";
    else status.textContent = "未获得传感器权限；请使用 Android Chrome，并确认系统未限制传感器访问。";
  }
});

calibrateButton.addEventListener("click", () => {
  if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ type: "calibrate" }));
  status.textContent = "已发送校准请求。";
  navigator.vibrate?.(30);
});

function requestCast() {
  if (!enabled || !playerId || socket.readyState !== WebSocket.OPEN) return;
  socket.send(JSON.stringify({
    type: "cast",
    eventId: ++castSequence,
    timestamp: Date.now()
  }));
  status.textContent = "已释放咒语。";
  navigator.vibrate?.([24, 26, 24]);
}

let lastPointerCast = 0;
castButton.addEventListener("pointerdown", (event) => {
  event.preventDefault();
  lastPointerCast = performance.now();
  requestCast();
});
castButton.addEventListener("click", () => {
  if (performance.now() - lastPointerCast > 400) requestCast();
});

window.addEventListener("deviceorientation", (event) => {
  sensorEventCount += 1;
  lastOrientation = { alpha: event.alpha ?? 0, beta: event.beta ?? 0, gamma: event.gamma ?? 0 };
  orientationText.textContent = `${lastOrientation.alpha.toFixed(0)}° / ${lastOrientation.beta.toFixed(0)}° / ${lastOrientation.gamma.toFixed(0)}°`;
}, true);
window.addEventListener("devicemotion", (event) => {
  sensorEventCount += 1;
  const rate = event.rotationRate ?? {};
  lastRotationRate = { alpha: rate.alpha ?? 0, beta: rate.beta ?? 0, gamma: rate.gamma ?? 0 };
  const linear = event.acceleration;
  const withGravity = event.accelerationIncludingGravity;
  const gravitySample = {
    x: withGravity?.x ?? 0,
    y: withGravity?.y ?? 0,
    z: withGravity?.z ?? 0
  };
  const hasLinearAcceleration = linear?.x != null || linear?.y != null || linear?.z != null;
  if (!hasLinearAcceleration && (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)) {
    // Android browsers frequently expose only accelerationIncludingGravity.
    // Estimate gravity with a low-pass filter, then subtract it so Unity gets
    // a usable short-term linear-acceleration signal instead of constant 9.8.
    const gravityBlend = 0.08;
    gravityEstimate = {
      x: gravityEstimate.x + (gravitySample.x - gravityEstimate.x) * gravityBlend,
      y: gravityEstimate.y + (gravitySample.y - gravityEstimate.y) * gravityBlend,
      z: gravityEstimate.z + (gravitySample.z - gravityEstimate.z) * gravityBlend
    };
  }
  lastAcceleration = {
    x: hasLinearAcceleration ? (linear.x ?? 0) : gravitySample.x - gravityEstimate.x,
    y: hasLinearAcceleration ? (linear.y ?? 0) : gravitySample.y - gravityEstimate.y,
    z: hasLinearAcceleration ? (linear.z ?? 0) : gravitySample.z - gravityEstimate.z,
    available: hasLinearAcceleration || (withGravity?.x != null || withGravity?.y != null || withGravity?.z != null)
  };
  lastAccelerationIncludingGravity = {
    x: withGravity?.x ?? 0,
    y: withGravity?.y ?? 0,
    z: withGravity?.z ?? 0
  };
  rotationRateText.textContent = `${lastRotationRate.alpha.toFixed(0)} / ${lastRotationRate.beta.toFixed(0)} / ${lastRotationRate.gamma.toFixed(0)} °/s`;
  accelerationText.textContent = lastAcceleration.available
    ? `${lastAcceleration.x.toFixed(2)} / ${lastAcceleration.y.toFixed(2)} / ${lastAcceleration.z.toFixed(2)} m/s²`
    : "此浏览器未提供去重力加速度；仅映射姿态";
}, true);

setInterval(() => {
  fpsText.textContent = `${sentInWindow} Hz`;
  sentInWindow = 0;
}, 1000);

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
  sentInWindow += 1;
}, 1000 / 60);
