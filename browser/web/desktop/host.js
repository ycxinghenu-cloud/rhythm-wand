import { initSongLibrary } from './song-library.js';
import { phoneUrl, playerStatus } from './pair-state.mjs';

const get = (id) => document.getElementById(id);
const menu = get('menu'), room = get('room'), panel = get('room-panel');
const status = get('status'), qr = get('qr');
let timer = null, generation = 0, activeRequest = null;
let player = 'P1', lastQrUrl = '', currentInfo = null;

function clearQr(message) {
  qr.hidden = true;
  qr.removeAttribute('src');
  lastQrUrl = '';
  get('controller-url').textContent = '';
  get('qr-message').hidden = false;
  get('qr-message').textContent = message;
}

function renderRoom(data) {
  panel.hidden = false;
  get('room-code').textContent = player;
  document.querySelectorAll('[data-player]').forEach((button) => {
    button.setAttribute('aria-pressed', String(button.dataset.player === player));
  });
  for (const id of ['P1', 'P2']) {
    const state = playerStatus(data?.lanAvailable === false ? null : data?.players?.[id]);
    get(id).textContent = `${id}：${state.text}`;
    get(id).classList.toggle('connected', state.connected);
  }
  const url = phoneUrl(data, player);
  if (data?.lanAvailable === false) {
    status.textContent = '电脑网络已改变，请重新启动连接服务后扫码。';
    clearQr('等待恢复局域网连接');
  } else if (!url) {
    status.textContent = '正在等待 HTTPS 入口，请稍候；长时间无响应时请查看启动窗口。';
    clearQr('正在准备安全连接…');
  } else {
    status.textContent = '两台手机分别扫描 P1、P2 的二维码，连接各自的魔杖。';
    get('controller-url').textContent = url;
    get('scan-caption').textContent = `扫描 ${player} 二维码，连接你的魔杖`;
    if (lastQrUrl !== url) {
      qr.hidden = true;
      get('qr-message').hidden = false;
      get('qr-message').textContent = '正在生成二维码…';
      qr.alt = `${player} 手机控制页面二维码`;
      qr.src = `/qr.png?player=${player}&v=${Date.now()}`;
      lastQrUrl = url;
    }
  }
  get('network-addresses').textContent = `电脑局域网地址：${data?.lanAddress || '未检测到'}。电脑与手机须连接同一可互通的 Wi-Fi 或热点；手机点击“启用传感器并连接”，允许权限后重新校准。更换网络或重启服务后请重新扫码。`;
}

qr.addEventListener('load', () => {
  if (!lastQrUrl || !qr.hasAttribute('src')) return;
  qr.hidden = false;
  get('qr-message').hidden = true;
});
qr.addEventListener('error', () => {
  clearQr('二维码加载失败，正在重试…');
});

function stopPolling() {
  generation++;
  clearTimeout(timer);
  timer = null;
  activeRequest?.abort();
  activeRequest = null;
}

async function updateRoom(current) {
  const controller = new AbortController();
  activeRequest = controller;
  const timeout = setTimeout(() => controller.abort(), 4000);
  try {
    const response = await fetch('/info', { cache: 'no-store', signal: controller.signal });
    if (!response.ok) throw new Error('连接服务不可用');
    const data = await response.json();
    if (current !== generation) return;
    currentInfo = data;
    renderRoom(data);
  } catch {
    if (current !== generation) return;
    currentInfo = null;
    renderRoom(null);
    status.textContent = '连接服务不可用，请重新运行“启动网页试玩.cmd”。';
    clearQr('等待连接服务恢复');
  } finally {
    clearTimeout(timeout);
    if (activeRequest === controller) activeRequest = null;
    if (current === generation) timer = setTimeout(() => updateRoom(current), 750);
  }
}

function showMenu() {
  stopPolling();
  get('library').hidden = true;
  room.hidden = true;
  menu.hidden = false;
}

function enterCoop() {
  stopPolling();
  menu.hidden = true;
  get('library').hidden = true;
  room.hidden = false;
  currentInfo = null;
  renderRoom(null);
  updateRoom(generation);
}

document.querySelector('[data-action="coop"]').addEventListener('click', enterCoop);
get('back').addEventListener('click', showMenu);
document.querySelectorAll('[data-player]').forEach((button) => {
  button.addEventListener('click', () => {
    player = button.dataset.player;
    renderRoom(currentInfo);
  });
});
const songLibrary = initSongLibrary(showMenu);
document.querySelector('[data-action="library"]').addEventListener('click', () => {
  stopPolling();
  menu.hidden = true;
  room.hidden = true;
  songLibrary.open();
});
window.addEventListener('pagehide', stopPolling);
window.addEventListener('pageshow', (event) => {
  if (event.persisted && !room.hidden) enterCoop();
});
// Unity's existing Open phone QR button still opens the pairing screen directly.
if (location.pathname === '/pair') enterCoop();
