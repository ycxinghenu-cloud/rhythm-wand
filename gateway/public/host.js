const status = document.querySelector("#status");
const panel = document.querySelector("#room-panel");
const socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws`);

socket.addEventListener("open", () => socket.send(JSON.stringify({ type: "create-room" })));
socket.addEventListener("close", () => { status.textContent = "网关连接已断开，请刷新此页面。"; });
socket.addEventListener("message", ({ data }) => {
  const message = JSON.parse(data);
  if (message.type === "room-created") {
    status.textContent = "请让手机扫描二维码或输入下方地址。";
    panel.hidden = false;
    document.querySelector("#room-code").textContent = message.roomId;
    document.querySelector("#controller-url").textContent = message.controllerUrl;
    document.querySelector("#qr").src = `/qr?url=${encodeURIComponent(message.controllerUrl)}`;
    document.querySelector("#network-addresses").textContent = message.networkAddresses?.length
      ? `当前二维码地址：${message.controllerUrl}。若手机打不开，请确认手机和电脑在同一热点，并尝试：${message.networkAddresses.join("、")}`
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
