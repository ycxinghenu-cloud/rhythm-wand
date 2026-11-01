# 原 UI 接入网页版动作连接

## 配对步骤

1. 电脑与手机先连到同一个可互通的 Wi-Fi 或热点。使用 iPhone 热点时，可以由 P1 手机开热点，电脑与 P2 手机加入；P1 在自己的 Safari 中打开控制页。
2. 双击项目根目录 `启动网页界面.cmd`，等待 HTTPS 隧道启动成功。浏览器打开 `http://127.0.0.1:8766/`；点原 UI 的“双人对战”，看到当前二维码。
3. Unity Hub 打开本项目的 `Unity_Project_MusicGame`，打开 `Assets/Scenes/MotionMappingDemo.unity`，点 Play。请关闭其他原型游戏以免占用 UDP 5005。此启动脚本只启动网页与网络，没有重新构建或修改 Unity。
4. P1 先扫二维码，使用 Safari 或 Chrome 打开，点击手机中央按钮并允许传感器权限。保持舒适握姿，轻轻转动，待电脑显示 P1“动作已连接”；初始校准约 2.5 秒。P2 再扫同一个二维码并重复操作。
5. 原有 Unity 快捷键 C / V 分别校准 P1 / P2。退出试玩后停止 Unity Play，双击 `停止网页连接.cmd`。

手机不需要安装 App 或手动信任证书。仍需要支持相关传感器 API 和 WebRTC 的浏览器，以及可互通的局域网；不是所有手机、浏览器和校园网络都保证支持。

## 本次修改范围

```text
电脑操作台：http://127.0.0.1:8766/（仅本机）
手机页面：cloudflared 提供可信 HTTPS 入口
连接协商：公网 WSS
手机动作：局域网 WebRTC DataChannel（不可靠、丢弃积压旧帧）
按钮及校准：局域网可靠、有序 DataChannel
送入原游戏：Python 转成原 motion/calibrate/cast 格式 → 本机 UDP 5005 → 原 Unity 接收器
```

- 无 STUN/TURN 公网动作兜底，WSS 不转发动作、校准或按钮事件。
- 同一二维码按加入次序分配 P1、P2。切后台再返回同一手机页面会重连，保留该页面的身份；短暂断开时席位保留 60 秒，其他手机不能立即抢占。
- 健康的局域网动作连接不会因为单独的 WSS 中断立即停止。局域网连接失效时重试，持续失败会提示用户，不显示假连接成功。
- 重连不会自动重置游戏里的旋转基准。完整刷新控制页面会按原 UI 逻辑重新初始校准。
- 每次重新启动服务都会生成新房间和新的临时 HTTPS 入口；需要重新扫码，同时退出再进入 Unity Play，让原接收器接纳新房间。
- 保留原 HTML、CSS、Logo、背景视频、曲库、场景、旋转与平移算法。释放事件可到达 UDP 入口；原 Unity Demo 尚未消费 cast 事件，本次未添加施法玩法。
- 原 `npm run dev`、`npm start`、`gateway/start-https.ps1` 已作为兼容入口转到本服务。直接双击根目录启动文件即可，不需要 Node.js。

## 首次运行及排障

- 需要 Windows、Python 3.12 x64、项目匹配版本的 Unity。`cloudflared.exe` 已随项目附带；Python 依赖首次启动自动安装到 `browser/vendor`，此目录不提交到 Git。
- 若 Python 路径不对，可在 PowerShell 设置 `$env:WAND_PYTHON='实际的python.exe完整路径'` 后运行 `browser/start.ps1`。
- 电脑必须能够连通 Cloudflare 才能建立 HTTPS 入口。不需要专门为局域网动作开启 VPN/TUN；若已启用代理，须保证不劫持或阻断局域网。启动失败看 `browser/runtime/tunnel.log`，Python 报错看 `relay-error.log`。
- 网页能打开而动作无法连接：先核实同一网络、热点是否允许设备互通。再右键根目录 `允许手机局域网连接.cmd`，以管理员身份运行，给当前 Python 与所选物理网卡放行局域网 UDP，不要关闭整个 Windows 防火墙。
- 换 Wi-Fi/热点后重新启动服务并重新扫码。不要保存临时二维码作为永久入口；仅手改 `http` 为 `https` 不能建立有效服务。
- 重复启动时，脚本会停止本目录记录的服务，等待其退出和端口释放。若仍提示 `TCP 8766 is still occupied (PID: ...)`，说明检查时仍有进程监听此端口；应停止对应版本的连接服务后再启动，不要随意结束其他 Python 程序。
- 手机链接只给本次参与者；公开入口只提供控制页、必要资源和信令，主菜单、曲库、房间管理接口仅允许本机访问。运行令牌与日志保存在被 Git 忽略的 `runtime`。
- `start.ps1 -NoTunnel` 仅用于本地 UI 测试，不生成供手机使用的 HTTP 二维码。

## 自动验证

先安装好 `requirements.txt` 中的依赖（通常首次启动已经完成），在项目根目录运行：

```powershell
# 仅开发测试需要 Node，不属于正常试玩前置条件
node browser/test_controller.mjs

# 将地址替换为电脑当前物理 Wi-Fi/热点的 IPv4
python browser/test_connection.py --lan-ip 172.20.10.2
```

真实套接字测试使用独立临时 HTTP/UDP 端口，模拟两名玩家，检查数据格式、重连、按钮、校准、第三设备拒绝及禁止 WSS 动作转发，不启动 Unity，也不停止已有试玩服务。测试通过不代表已经完成真机验收；需要用手机实际检查首次连接、跟随和切后台后的恢复。

2026-11-01 核对：上述本机双端套接字与浏览器控制测试通过；真实 HTTPS 页面及资源可以访问，电脑主菜单、曲库试听、音频分段加载和二维码显示正常。与修改前比对的 109 个 HTML/CSS/素材/Unity 文件内容完全一致。真机体验需在实际 Wi-Fi/热点上继续验收。
