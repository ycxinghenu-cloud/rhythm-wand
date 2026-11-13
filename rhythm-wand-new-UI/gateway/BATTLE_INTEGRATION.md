# 网页菜单与独立 PVE 战斗窗口

## 启动

保持两个工程为同级目录：

```text
Software Engineering/
├─ rhythm-wand-new-UI/gateway/
└─ PVE_Scene_Prototype/
   └─ Builds/Windows/PVEBattle.exe
```

在 `gateway` 运行：

```powershell
npm install
npm run dev
```

在运行网关的电脑上打开 `http://localhost:8080`，先点击“单人模式”或“双人模式”进入选曲页。点击“选择此曲”后进入手机连接界面，网页创建房间并自动打开独立战斗窗口，默认进入霍格沃茨大厅，同时传入模式和所选 SongId。不需要先连接手机，也不需要手动打开 Unity 编辑器或旧柱体 Demo。选曲页可通过返回按钮或 Esc 重新选择模式；确认曲目前不创建房间或启动战斗。

手机仍使用房间二维码连接同一网络。单人接受 P1，双人接受 P1/P2。手机“释放”按下时触发一次普通受击预览。体感数据已接入会话层；正式挥杖识别、音符判定、生命值结算尚未实现。

战斗窗口左下角 `DEBUG +` 打开调试面板，包含四场景、单双人切换、形态、受击、分数/Combo、战斗特效和返回。先选择 PLAYER 1 / PLAYER 2，各侧 Boss 的形态、受击和特效独立。
切场景保留模式、手机房间与双方分数，目标场景 Boss 恢复默认形态并清除旧效果。切模式停止在途特效和受击；单人禁用 P2 Boss、屏幕特效和输入，切回双人可继续使用。

点击战斗内“返回主菜单”、网页返回按钮或关闭战斗窗口，会结束当前房间并返回网页菜单，正常返回不显示提示文字或曲目播放区域。重新进入需要重新扫码；网页刷新期间正在进行的战斗可通过再次选择模式并确认曲目恢复连接，不会重复启动进程，恢复时沿用正在运行的战斗会话。网页仅在选曲时播放试听音乐，点击“选择此曲”后用 1 秒渐弱至静音并停止；再次进入选曲恢复正常试听音量。Unity 当前尚未接入战斗音乐播放。

## 修改 Unity 后重新构建

新目录首次构建会导入资源并编译着色器，可能需要数分钟。保持构建终端打开，等待 `Battle ready:`；脚本会每 15 秒提示仍在导入/构建。不要在等待期间重复运行 `npm run build:battle`。若提示工程已被 Unity 占用，等待已有构建完成，或保存并关闭该工程的 Unity 编辑器后再执行；脚本会在启动前检查占用，保护正在运行的构建及其日志。

在 Unity 中编辑 `PVE_Scene_Prototype`。可直接使用 Unity 菜单：

```text
PVE Environment → Common → Build Windows Battle
```

或关闭该工程的 Unity 编辑器后，在 `gateway` 运行：

```powershell
npm run build:battle
```

输出固定为 `PVE_Scene_Prototype/Builds/Windows/PVEBattle.exe`，构建日志在 `PVE_Scene_Prototype/Logs/PVE_WindowsBuild.log`。退出正在运行的战斗窗口再重新打包。更新后下次从网页进入即可使用，无须修改网页资源。

可选配置（PowerShell 环境变量）：

- `UNITY_EDITOR_PATH`：Unity 6000.3.24f1 编辑器可执行文件；默认使用 Unity Hub 的标准安装位置。
- `PVE_EXECUTABLE`：已构建的战斗程序绝对路径；浏览器不能指定此路径。
- `PORT`：网页网关端口，默认 8080。
- `UNITY_UDP_PORT`：本机战斗接收端口，默认 5005。关闭占用同一端口的旧 Unity Demo。

复制程序到其他电脑时需要复制整个 `Builds/Windows` 文件夹，包括 `PVEBattle_Data`、`UnityPlayer.dll` 等依赖，不能只复制 exe。浏览器菜单须在网关所在电脑打开；其他设备仍可作为手机手柄。

## 接口与生命周期

- `battle-launcher.mjs`：管理固定可执行程序、启动参数、状态回传、重复启动和超时退出。控制通道只绑定回环地址，带随机会话凭据、递增指令编号、重发与确认；凭据不发送给网页或写入日志。
- `server.mjs`：保留 `create-room`、`join-controller`、`motion`、`calibrate`、`cast`；新增主机专用的 `start-battle`、`stop-battle`、`battle-command`。
- `PveBattleSession`：跨场景保存模式、房间、歌曲标识和手机数据，异步加载场景；通过 `MotionReceived`、`CalibrationRequested`、`TryGetMotion` 向后续玩法提供输入。
- `PveBattleStats`：两位玩家独立得分/Combo 的显示数据，不含计分规则。
- `PveBattleVfxController`：分玩家播放魔法弹、火焰、护盾、治疗，并提供指定侧 Boss 形态/受击访问。
- `PveBattleNavigation`：创建默认收起的调试面板，可用 SetDebugControlsEnabled(false) 整体隐藏。
- `PveViewModeController`、`PveBossFormController`、`PveBossHitFeedback`：继续负责已有画面模式、形态和受击效果。

浏览器只能请求允许的模式/场景/操作，不能提交任意命令或可执行路径。旧 `Unity_Project_MusicGame` 与 `unity/` 保留用于参考，不再是网页启动目标。

完整接口、字段、生命周期和缺口见 [GAMEPLAY_INTEGRATION.md](../../PVE_Scene_Prototype/GAMEPLAY_INTEGRATION.md)。当前边界：

- 普通 Editor Play 默认不打开 UDP 输入，手机联调使用网页启动的独立程序。
- cast 按下直接触发对应玩家受击，尚无公开施法事件；校准仅通知，算法由玩法实现。
- 网页 battle-command 只支持 scene/mode/attack/form/quit，未传 playerId，attack/form 默认作用于 P1。新战斗特效和计分无远程命令。
- Unity 状态 hitCount 为双方预览受击次数之和，damaged 仅为 P1；没有分玩家分数/Combo/生命值回传。
- SongId 只是启动时歌曲标识，没有音乐进度、暂停/跳转或节拍同步。

## 验证

先生成 Windows 构建，再运行：

```powershell
npm run test:battle
npm run test:battle-ui
```

前者使用实际网关与实际 Unity player，测试模式、四场景、模拟手机输入、受击、重复启动、重连和退出；后者使用独立的无头 Edge 测试网页选曲、单人/双人按钮、启动与返回，不截图。测试使用临时网关与 UDP 端口，不连接真实手机。

Unity 导航按钮的指针事件验证入口为 `PveEnvironment.Editor.PveBattleNavigationValidation.Run`，批处理运行时不传 `-quit`。测试完成后自动退出。
战斗特效隔离和生命周期验证入口为 `PveEnvironment.Editor.PveCombatVfxValidation.Run`，同样不传 `-quit`，不截图。
