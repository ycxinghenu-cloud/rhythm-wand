import dgram from "node:dgram";
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { spawn } from "node:child_process";
import { EventEmitter } from "node:events";
import { fileURLToPath } from "node:url";

export const SCENES = ["GreatHall", "ForbiddenForest", "Chamber", "BattleBridge"];
export const MODES = ["single", "dual"];
const here = path.dirname(fileURLToPath(import.meta.url));

// Only server-side configuration can select an executable. Browser messages
// contain session data, never paths, shell commands or additional arguments.
export class BattleLauncher extends EventEmitter {
  constructor({ executable = process.env.PVE_EXECUTABLE ?? path.resolve(here, "../../PVE_Scene_Prototype/Builds/Windows/PVEBattle.exe"),
    udpPort = Number(process.env.UNITY_UDP_PORT ?? 5005), headless = false, startupTimeout = 90000 } = {}) {
    super();
    this.executable = executable;
    this.udpPort = udpPort;
    this.headless = headless;
    this.startupTimeout = startupTimeout;
    this.socket = dgram.createSocket("udp4");
    this.ready = new Promise((resolve, reject) => {
      this.socket.once("error", reject);
      this.socket.bind(0, "127.0.0.1", () => resolve(this.socket.address().port));
    });
    this.socket.on("message", (bytes, peer) => this.receive(bytes, peer));
    this.socket.on("error", () => {});
    this.commandId = 0;
    this.pending = new Map();
    this.timer = setInterval(() => this.tick(), 250);
    this.timer.unref();
  }

  snapshot() {
    return this.child ? { type: "battle-status", ...this.session, ...this.state, pid: this.child.pid } : null;
  }

  async start(session) {
    if (!MODES.includes(session.mode) || !SCENES.includes(session.sceneId)) throw new Error("无效的模式或场景。");
    if (this.starting) { await this.starting; return this.start(session); }
    if (this.child) {
      if (session.roomId !== this.session.roomId) throw new Error("已有战斗窗口，请先返回主菜单。");
      return this.snapshot();
    }
    this.starting = this.launch(session);
    try { return await this.starting; } finally { this.starting = null; }
  }

  async launch(session) {
    const replyPort = await this.ready;
    if (this.closed) throw new Error("网关正在关闭。");
    if (!fs.existsSync(this.executable)) throw new Error("尚未找到战斗程序，请先运行 npm run build:battle。");
    this.session = { roomId: session.roomId, mode: session.mode, sceneId: session.sceneId, songId: String(session.songId ?? "").slice(0, 120) };
    this.token = crypto.randomBytes(24).toString("hex");
    this.state = { status: "starting", ready: false };
    this.startedAt = this.lastSeen = Date.now();
    this.failure = null;
    this.pending.clear();
    this.commandId = 0;
    const args = ["--rw-mode", session.mode, "--rw-scene", session.sceneId, "--rw-room", session.roomId,
      "--rw-token", this.token, "--rw-reply-port", String(replyPort), "--rw-udp-port", String(this.udpPort),
      "--rw-song", this.session.songId, "-screen-fullscreen", "0", "-screen-width", "1600", "-screen-height", "900",
      "-logFile", path.join(path.dirname(this.executable), "Player.log")];
    if (this.headless) args.push("-batchmode");
    const child = spawn(this.executable, args, { cwd: path.dirname(this.executable), shell: false, windowsHide: this.headless, stdio: "ignore" });
    this.child = child;
    child.once("error", () => this.finish(child, "战斗程序启动失败，请检查构建文件是否完整。"));
    child.once("exit", (code) => this.finish(child, this.failure ?? (code ? `战斗程序意外退出（${code}）。` : null)));
    this.emit("status", this.snapshot());
    return this.snapshot();
  }

  receive(bytes, peer) {
    if (!this.child || peer.address !== "127.0.0.1" || peer.port !== this.udpPort) return;
    let data;
    try { data = JSON.parse(bytes.toString()); } catch { return; }
    if (data.token !== this.token || data.type !== "battle-state") return;
    this.lastSeen = Date.now();
    if (data.error) { this.failure = "战斗通信初始化失败，请关闭占用端口的旧 Unity Demo 后重试。"; this.child.kill(); return; }
    if (!MODES.includes(data.mode) || !SCENES.includes(data.sceneId)) return;
    for (const id of this.pending.keys()) if (id <= data.lastCommandId) this.pending.delete(id);
    this.state = { status: data.loading ? "loading" : "running", ready: true, mode: data.mode, sceneId: data.sceneId,
      hitCount: data.hitCount, damaged: data.damaged, activeCameras: data.activeCameras, playerCount: data.playerCount };
    this.emit("status", this.snapshot());
  }

  command(action, value = "") {
    if (!this.child) throw new Error("战斗窗口尚未启动。");
    if (!(action === "quit" || action === "scene" && SCENES.includes(value) || action === "mode" && MODES.includes(value)
      || action === "attack" && ["normal", "fire"].includes(value) || action === "form" && ["normal", "damaged"].includes(value))) throw new Error("无效的战斗指令。");
    const packet = { type: "battle-command", token: this.token, commandId: ++this.commandId, action, value };
    this.pending.set(packet.commandId, packet);
    this.send(packet);
    return packet.commandId;
  }

  send(packet) {
    this.socket.send(Buffer.from(JSON.stringify(packet)), this.udpPort, "127.0.0.1", () => {});
  }

  tick() {
    if (!this.child) return;
    if ((!this.state.ready && Date.now() - this.startedAt > this.startupTimeout) ||
        (this.state.ready && Date.now() - this.lastSeen > 45000)) {
      this.failure = "战斗程序长时间未响应，请重新进入。";
      this.child.kill();
      return;
    }
    this.send({ type: "battle-command", token: this.token, commandId: 0, action: "ping" });
    for (const packet of this.pending.values()) this.send(packet);
  }

  stop(roomId) {
    if (!this.child || this.session.roomId !== roomId) return;
    this.command("quit");
    const ownedChild = this.child;
    clearTimeout(this.stopTimer);
    this.stopTimer = setTimeout(() => { if (this.child === ownedChild) ownedChild.kill(); }, 5000);
    this.stopTimer.unref();
  }

  finish(child, error) {
    if (this.child !== child) return;
    const roomId = this.session.roomId;
    this.child = null;
    this.pending.clear();
    clearTimeout(this.stopTimer);
    this.emit("ended", { type: "battle-ended", roomId, error });
  }

  close() {
    this.closed = true;
    clearInterval(this.timer);
    clearTimeout(this.stopTimer);
    this.child?.kill();
    this.socket.close();
  }
}
