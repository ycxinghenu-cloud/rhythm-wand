// Web menu/room UI launches the separate PVE player on this computer.
import { initSongLibrary } from "./song-library.js";
const get = (id) => document.getElementById(id);
const menuScreen = get("menu"), roomScreen = get("room"), status = get("status"), panel = get("room-panel");
let socket = null, mode = "dual", canLaunch = false, launching = false, activeBattle = false;

function showMenu(message = "") {
  songLibrary.stop();
  get("library").hidden = true;
  roomScreen.hidden = true; menuScreen.hidden = false;
  const previous = socket; socket = null;
  previous?.close();
  canLaunch = launching = activeBattle = false;
  panel.hidden = true;
  get("menu-status").textContent = typeof message === "string" ? message : "";
  document.querySelector(`[data-action="${mode === "single" ? "solo" : "coop"}"]`).focus();
}

function renderMode(value) {
  mode = value === "single" ? "single" : "dual";
  const single = mode === "single";
  get("room-title").textContent = single ? "单人模式" : "双人模式";
  get("controller-instructions").textContent = single
    ? "使用一台手机浏览器扫描二维码，加入 P1。"
    : "使用两台手机浏览器分别扫描二维码，依次加入 P1、P2。";
  get("assembly-title").textContent = single ? "独自施法" : "结伴施法";
  get("assembly-intro").textContent = single ? "连接一台手机，或先预览战斗场景" : "连接两台手机，或先预览战斗场景";
  get("P2").hidden = single;
  get("room-footer").textContent = `${single ? "单人冒险" : "双人合作"} · 以旋律为咒，以魔杖为声`;
}

function send(message) { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message)); }
function startBattle() {
  if (!canLaunch || launching) return;
  launching = true; get("launch-battle").disabled = true;
  status.textContent = activeBattle ? "战斗窗口已打开，可切回窗口继续。" : "正在打开战斗窗口，首次加载可能需要一些时间…";
  send({ type: "start-battle", sceneId: "GreatHall", songId: songLibrary.getSelectedSongId() });
}

function enterBattle(selectedMode) {
  if (socket) return;
  renderMode(selectedMode);
  get("menu-status").textContent = "";
  get("library").hidden = true;
  menuScreen.hidden = true; roomScreen.hidden = false;
  canLaunch = launching = activeBattle = false;
  panel.hidden = true;
  for (const id of ["P1", "P2"]) {
    get(id).textContent = `${id}：等待连接`;
    get(id).classList.remove("connected");
  }
  status.textContent = "正在创建房间…";
  get("launch-battle").disabled = true; get("back").disabled = false;
  get("launch-battle").textContent = "打开战斗窗口";
  get("back").focus();
  const connection = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
  socket = connection;
  connection.addEventListener("open", () => {
    if (socket === connection) send({ type: "create-room", mode: selectedMode });
  });
  connection.addEventListener("close", () => {
    if (socket !== connection) return;
    canLaunch = launching = false; socket = null;
    status.textContent = "网关连接已断开，请返回主菜单后重新进入。";
    get("launch-battle").disabled = true; get("back").disabled = false;
  });
  connection.addEventListener("message", ({ data }) => {
    if (socket !== connection) return;
    const message = JSON.parse(data);
    if (message.type === "room-created") {
      renderMode(message.mode);
      canLaunch = message.canLaunch;
      panel.hidden = false;
      get("room-code").textContent = message.roomId;
      get("controller-url").textContent = message.controllerUrl;
      get("qr").src = `/qr?url=${encodeURIComponent(message.controllerUrl)}`;
      get("launch-battle").disabled = !canLaunch;
      if (canLaunch) startBattle();
      else status.textContent = "请在运行网关的电脑上打开主菜单启动战斗；手机请使用二维码中的手柄页面。";
    }
    if (message.type === "room-status") {
      renderMode(message.mode);
      for (const player of message.players) {
        get(player.playerId).textContent = `${player.playerId}：${player.connected ? "已连接" : "等待连接"}`;
        get(player.playerId).classList.toggle("connected", player.connected);
      }
    }
    if (message.type === "battle-status") {
      activeBattle = true;
      renderMode(message.mode);
      launching = !message.ready;
      get("launch-battle").disabled = launching;
      get("launch-battle").textContent = "战斗窗口已打开";
      status.textContent = message.ready
        ? (message.status === "loading" ? "正在切换场景…" : "")
        : "正在加载战斗窗口…";
    }
    if (message.type === "battle-error") {
      launching = false;
      status.textContent = message.message;
      get("launch-battle").disabled = !canLaunch;
      get("launch-battle").textContent = "重试打开战斗";
      get("back").disabled = false;
    }
    if (message.type === "battle-ended") showMenu(message.error || "");
  });
}

get("back").addEventListener("click", () => {
  if (!socket || socket.readyState !== WebSocket.OPEN) { showMenu(); return; }
  get("back").disabled = true; status.textContent = "正在返回主菜单…";
  send({ type: "stop-battle" });
});
get("launch-battle").addEventListener("click", startBattle);
function chooseMode(selectedMode) {
  if (menuScreen.hidden) return;
  renderMode(selectedMode);
  get("menu-status").textContent = "";
  get("library-mode").textContent = `${mode === "single" ? "单人模式" : "双人模式"} · 选择本局曲目`;
  menuScreen.hidden = true;
  songLibrary.open();
}

const songLibrary = initSongLibrary({ onCancel: showMenu, onSelect: () => enterBattle(mode) });
document.querySelector('[data-action="coop"]').addEventListener("click", () => chooseMode("dual"));
document.querySelector('[data-action="solo"]').addEventListener("click", () => chooseMode("single"));
