# MusicGame · 手机体感柱体映射 Demo

本仓库当前实现第一阶段的联调底座：两台手机浏览器将姿态、角速度与线性加速度发送到本机 Node 网关；网关只保留每位玩家的最新帧，经本机 UDP 转发给 Unity。Unity 左右半屏分别呈现 P1/P2 第一人称视角：柱体初始在视野下方，在以相机为球心的前方球面上做虚拟平移，同时独立旋转；上下端对应手机顶部和底部。

## 团队协作与上传规范

开始修改前，请阅读[团队协作规范](CONTRIBUTING.md)，其中包含分支、提交命名、文件存放、PR审核和合并流程。

## 启动网关

```powershell
cd gateway
npm install
npm run dev
```

浏览器打开命令行显示的 `http://电脑局域网IP:8080`。页面会创建房间码与二维码；两台手机加入相同房间后自动分别获得 P1、P2 槽位。

> iPhone/iPad 通常要求 HTTPS 才能读取姿态/运动传感器。网关支持通过 `HTTPS_CERT`、`HTTPS_KEY` 环境变量启用 HTTPS；局域网证书的创建与信任需要在真实设备上确认后单独配置。

## Unity

详细导入步骤见 [unity/Assets/MusicGameMotionDemo/README.md](unity/Assets/MusicGameMotionDemo/README.md)。

当前课程项目已经包含同一套脚本，目录为 `Unity_Project_MusicGame/Assets/MusicGameMotionDemo`。在 Unity 菜单中选择 `MusicGame > Motion Demo > Create or Open Demo Scene` 可自动生成并保存 `Assets/Scenes/MotionMappingDemo.unity`，然后点击 Play。

## Android 真机联调

1. 电脑和 Android 手机连接同一个 Wi-Fi。
2. 在电脑运行 `cd gateway; npm.cmd run dev`（Windows PowerShell 若阻止 `npm.ps1`，使用 `npm.cmd`）。
3. 用电脑浏览器打开启动日志中自动检测的地址；不要复用上一次网络环境生成的旧二维码或旧 IP。
4. 手机扫描二维码；两台手机会依次成为 P1、P2。
5. 使用 Android Chrome 打开页面，点击“启用体感控制”，保持准备姿势后点击“以当前姿势校准”。微信内置浏览器通常会屏蔽 DeviceMotion/DeviceOrientation，请从右上角选择“在浏览器中打开”。
6. Unity Play Mode 中观察对应柱体；柱体变色/拖尾表示速度数据正在生效。

手机控制页中的“线性加速度”必须显示数值（而非“仅映射姿态”）才能启用虚拟位移效果。它不是现实空间的精确定位：Unity 会把短时加速度积分为虚拟速度和原点位移，并以死区、阻尼及视角前方的球面约束限制漂移；当前暂时不自动回中，需重新校准才能回到起始位置。平移范围/惯性可在场景中 `MotionDemoBootstrap` Inspector 调整，详见 Unity 使用说明。

若手机无法打开地址，先确认 Windows 防火墙允许 Node.js 通过“专用网络”。网关会在每次启动时重新检测网络接口；切换校园网、手机热点或 Wi-Fi 后，应重启网关并重新生成二维码。若自动选择的接口仍不正确，才使用可选的 `$env:HOST_IP` 临时覆盖，不要把它写入项目文件。

若默认端口已被占用，可临时执行 `$env:PORT = "8083"` 再运行网关。

`npm.cmd run dev` 是稳定运行模式，不会自动监控文件，并且网关自身会在收到退出信号时清理 HTTP/WebSocket/UDP 资源。Windows 有时只终止 npm 外壳而遗留 Node 子进程；默认端口残留时执行 `npm.cmd run stop`。若使用了其他端口，执行 `powershell -NoProfile -ExecutionPolicy Bypass -File .\stop-gateway.ps1 -Port 8084`。该命令只停止占用指定 TCP 端口的 Node 网关，不会触碰其他程序。也可以直接运行 `node server.mjs`，此时 `Ctrl+C` 会直接发送给网关进程。

需要自动重启时才使用 `npm.cmd run dev:watch`；它只监控 `server.mjs` 和 `public`，不会监控 `node_modules`。

如果 Android 浏览器打开页面但没有传感器数据，请改用 Chrome 并通过 HTTPS 打开；现代浏览器可能将局域网 HTTP 页面视为不安全上下文。微信内置浏览器不作为体感控制器测试环境。

项目提供动态 HTTPS 启动脚本，会按当前 WLAN 地址生成本地证书，不会写死 IP：

```powershell
cd D:\Working\works\Homework\MusicGame\gateway
npm.cmd run start:https
```

手机首次打开 `https://当前WLAN地址:8443` 时会看到自签名证书警告，选择继续访问后再点击“启用体感控制”。切换网络后重新运行该脚本，它会为新的 WLAN 地址生成/选择证书。

如果姿态方向左右或前后相反，先记录具体动作，再修改 `CylinderMotionController.DeviceOrientationToQuaternion` 中的轴映射，不要修改网关协议。

无手机时可在另一个 PowerShell 窗口执行下列命令，验证双玩家房间和 UDP 转发：

```powershell
$env:GATEWAY_URL = "ws://127.0.0.1:8080/ws"
npm run simulate
```

## 网络边界

- 手机 → 网关：WebSocket，便于网页控制器访问传感器，无需安装 App。
- 网关 → Unity：UDP `127.0.0.1:5005`，不对局域网暴露 Unity 端口。
- 每个玩家的包均携带 `roomId`、`playerId`、`seq` 与时间戳；Unity 分别保存 P1/P2 最新状态，避免串台和积压。
