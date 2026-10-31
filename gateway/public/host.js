// 电脑端：主菜单 → 双人对战（联网扫码）
import { initSongLibrary } from "./song-library.js";
const menuScreen = document.querySelector("#menu");
const roomScreen = document.querySelector("#room");
const status = document.querySelector("#status");
const panel = document.querySelector("#room-panel");
const backButton = document.querySelector("#back");

let socket = null;

function showMenu() {
  document.querySelector("#library").hidden = true;
  roomScreen.hidden = true;
  menuScreen.hidden = false;
  // 返回主菜单时关闭房间连接（如需再次进入则重新创建）
  if (socket) { try { socket.close(); } catch {} socket = null; }
  panel.hidden = true;
  status.textContent = "正在创建房间…";
}

function enterCoop() {
  menuScreen.hidden = true;
  roomScreen.hidden = false;
  socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);
  socket.addEventListener("open", () => socket.send(JSON.stringify({ type: "create-room" })));
  socket.addEventListener("close", () => { status.textContent = "网关连接已断开，请重新进入。"; });
  socket.addEventListener("message", ({ data }) => {
    const message = JSON.parse(data);
    if (message.type === "room-created") {
      status.textContent = "请让手机扫描二维码或输入下方地址。";
      panel.hidden = false;
      document.querySelector("#room-code").textContent = message.roomId;
      document.querySelector("#controller-url").textContent = message.controllerUrl;
      document.querySelector("#qr").src = `/qr?url=${encodeURIComponent(message.controllerUrl)}`;
      document.querySelector("#network-addresses").textContent = message.networkAddresses?.length
        ? `若手机打不开，请确认手机和电脑在同一热点，并尝试：${message.networkAddresses.join("、")}`
        : "请使用启动日志显示的局域网地址访问此页面。";
    }
    if (message.type === "room-status") {
      for (const player of message.players) {
        const element = document.querySelector(`#${player.playerId}`);
        element.textContent = `${player.playerId}：${player.connected ? "已连接" : "等待连接"}`;
        element.classList.toggle("connected", player.connected);
      }
    }
  });
}

document.querySelector('[data-action="coop"]').addEventListener("click", enterCoop);
backButton.addEventListener("click", showMenu);
const songLibrary = initSongLibrary(showMenu);
document.querySelector('[data-action="library"]').addEventListener("click", () => {
  menuScreen.hidden = true;
  songLibrary.open();
});
