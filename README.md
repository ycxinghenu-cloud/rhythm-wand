# MusicGame · 手机体感魔杖 Demo

本仓库当前实现手机体感音游的第一阶段联调底座：两台 Android 手机通过 ARCore App 采集 6DoF 姿态，并通过 UDP 发送到本机 Node 网关；网关只保留每位玩家的最新帧，再通过本机 UDP 转发给 Unity。Unity 左右半屏分别呈现 P1/P2 第一人称视角，并在各自视角右下方生成一条由手机姿态驱动的虚拟魔杖。浏览器控制页仍可用于早期协议联调。

当前 Unity 映射使用“姿态角度 + 两段手臂 IK + 角速度”方案。手机姿态决定手腕在受限球面上的方向，肩膀、肘部和手腕通过两段 IK 求解，魔杖作为手部子物体沿前臂方向延伸；角速度用于挥动速度、颜色和拖尾。位置不依赖加速度积分，因此不会把手机的短时加速度当作现实世界的精确定位。

## 团队协作与上传规范

开始修改前，请阅读[团队协作规范](CONTRIBUTING.md)，其中包含分支、提交命名、文件存放、PR审核和合并流程。

## 启动网关

```powershell
cd gateway
npm.cmd install
npm.cmd run dev
```

浏览器打开启动日志显示的地址。网关会根据当前网络接口动态选择电脑地址，不要复用上一次网络生成的旧二维码；两台手机加入相同房间后自动分别获得 P1、P2 槽位。

> iPhone/iPad 通常要求 HTTPS 才能读取姿态/运动传感器。网关支持通过 `HTTPS_CERT`、`HTTPS_KEY` 环境变量启用 HTTPS；局域网证书的创建与信任需要在真实设备上确认后单独配置。

## Unity

详细操作步骤见 [unity/Assets/MusicGameMotionDemo/README.md](unity/Assets/MusicGameMotionDemo/README.md)。

当前课程项目已经包含同一套脚本，目录为 `Unity_Project_MusicGame/Assets/MusicGameMotionDemo`；仓库中的 `unity/Assets/MusicGameMotionDemo` 保留同步副本。打开 `Unity_Project_MusicGame` 后，在 Unity 菜单中选择 `MusicGame > Motion Demo > Create or Open Demo Scene` 可自动生成并保存 `Assets/Scenes/MotionMappingDemo.unity`，然后点击 Play。

方向箭头判定 HUD 目前默认关闭，后续重新设计判定系统时再启用 `MotionDemoBootstrap.enableDirectionHud`。

## Android 真机联调

### ARCore 手机 App 前置安装

使用 ARCore 手机 App 进行 6DoF 姿态控制前，请先在手机上完成以下安装：

1. 打开 [Google ARCore Android SDK Releases](https://github.com/google-ar/arcore-android-sdk/releases)，下载并安装与设备兼容的 `com.google.ar.core`（Google Play Services for AR）发布包。若应用商店无法搜索到该服务，可直接安装该页面提供的 APK，并在 Android 设置中允许当前浏览器或文件管理器安装未知应用。
2. 从本项目 GitHub 的 **Releases** 页面下载手机端发布 APK 并安装。该 APK 会在后续发布，上传后以 Release 中的 APK 文件为准；它与 `com.google.ar.core` 是两个独立的安装包，需要同时安装。
3. 启动手机端 App，允许相机和网络权限，再让它与电脑上的网关自动发现并连接。

`com.google.ar.core` 负责 ARCore 的相机和 6DoF 追踪，项目手机端 APK 负责采集姿态并发送给电脑。两者缺一不可。

1. 电脑和 Android 手机连接同一个 Wi-Fi 或手机热点。
2. 在电脑运行 `cd gateway; npm.cmd run dev`（Windows PowerShell 若阻止 `npm.ps1`，使用 `npm.cmd`）。
3. 启动手机端 ARCore App；它会自动发现网关并加入可用房间。若自动发现被网络隔离阻止，可在 App 的手动连接区域填写网关地址。
4. 两台手机会依次成为 P1、P2；保持“手持魔杖置于面前竖直向上”的准备姿势后，分别点击 App 中的校准按钮。
5. Unity Play Mode 中观察对应的虚拟魔杖。

手机只需要持续提供姿态和角速度。当前版本不要求线性加速度，也不把加速度积分为位置；魔杖的位置由手机相对校准姿态驱动的手腕目标和右臂 IK 计算得到。静止后保留当前姿态，不会自动回中；需要回到起手姿态时重新校准。手臂和魔杖参数可在场景中 `MotionDemoBootstrap` 运行时生成的 `VirtualArmController` 默认值中调整，详见 Unity 使用说明。

若手机无法打开地址，先确认 Windows 防火墙允许 Node.js 通过“专用网络”。网关会在每次启动时重新检测网络接口；切换校园网、手机热点或 Wi-Fi 后，应重启网关并重新生成二维码。若自动选择的接口仍不正确，才使用可选的 `$env:HOST_IP` 临时覆盖，不要把它写入项目文件。

若默认端口已被占用，可临时执行 `$env:PORT = "8083"` 再运行网关。

`npm.cmd run dev` 是稳定运行模式，不会自动监控文件，并且网关自身会在收到退出信号时清理 HTTP/WebSocket/UDP 资源。Windows 有时只终止 npm 外壳而遗留 Node 子进程；默认端口残留时执行 `npm.cmd run stop`。若使用了其他端口，执行 `powershell -NoProfile -ExecutionPolicy Bypass -File .\stop-gateway.ps1 -Port 8084`。该命令只停止占用指定 TCP 端口的 Node 网关，不会触碰其他程序。也可以直接运行 `node server.mjs`，此时 `Ctrl+C` 会直接发送给网关进程。

需要自动重启时才使用 `npm.cmd run dev:watch`；它只监控 `server.mjs` 和 `public`，不会监控 `node_modules`。

如果 Android 浏览器打开页面但没有传感器数据，请改用 Chrome 并通过 HTTPS 打开；现代浏览器可能将局域网 HTTP 页面视为不安全上下文。确认页面已点击“启用体感控制”，并在系统权限提示中允许传感器访问。微信内置浏览器不作为体感控制器测试环境。

项目提供动态 HTTPS 启动脚本，会按当前 WLAN 地址生成本地证书，不会写死 IP：

```powershell
cd D:\Working\works\Homework\MusicGame\gateway
npm.cmd run start:https
```

手机首次打开 `https://当前WLAN地址:8443` 时会看到自签名证书警告，选择继续访问后再点击“启用体感控制”。切换网络后重新运行该脚本，它会为新的 WLAN 地址生成/选择证书。

如果姿态方向左右或前后相反，先记录具体动作，再修改 `VirtualArmController.DeviceOrientationToQuaternion` 中的轴映射，不要修改网关协议。

无手机时可在另一个 PowerShell 窗口执行下列命令，验证双玩家房间和 UDP 转发：

```powershell
$env:GATEWAY_URL = "ws://127.0.0.1:8080/ws"
npm run simulate
```

## 当前 Unity 映射

- 每个玩家使用独立的第一人称相机和右臂，P1 位于左半屏，P2 位于右半屏。
- 校准姿态对应手持魔杖在面前竖直向上的起手礼；肩关节位于视角右下方，肘部向右侧弯曲。
- 手机姿态映射到受限的手腕方向，手腕位置保持在视角前方的固定半径范围内，避免手臂跑到相机后方。
- 魔杖是手部子物体，方向来自肘部到手腕的前臂方向，不再单独叠加一套旋转。
- 角速度只用于挥动反馈和 `IMotionGestureSource` 的动作数据；箭头判定 HUD 默认关闭。

Unity 编辑器中按 `C` 可校准 P1，按 `V` 可校准 P2；手机页面的校准按钮会校准对应玩家。

## 网络边界

- 手机 → 网关：WebSocket，便于网页控制器访问传感器，无需安装 App。
- 网关 → Unity：UDP `127.0.0.1:5005`，不对局域网暴露 Unity 端口。
- 每个玩家的包均携带 `roomId`、`playerId`、`seq` 与时间戳；Unity 分别保存 P1/P2 最新状态，避免串台和积压。
