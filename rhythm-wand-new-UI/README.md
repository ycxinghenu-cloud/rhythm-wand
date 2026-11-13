# 律动魔杖 Rhythm Wand

用手机当「魔杖」的双人体感节奏游戏。两名玩家站在同一台电脑前，各拿一部手机挥动，配合音乐一起打 Boss（魔法决斗主题）。

**现在做到哪一步**：网页主菜单已接入同级目录的 `PVE_Scene_Prototype`，流程为选择单人/双人 → 选曲 → 手机连接界面，同时打开独立 Unity 战斗窗口。主菜单仅保留两个模式入口，已移除设置与校准按钮。四个场景支持独立 Boss 形态、闪红/颤动、左右区域隔离和两名玩家独立的得分/Combo HUD；战斗特效包括四色魔法弹、火焰、护盾及受击裂纹、治疗。双人中间有淡金色分隔线，治疗十字已修复中心透明度叠加。

手机体感数据已通过网关接入，“释放”目前直接触发对应玩家的普通受击预览。魔杖模型/动作识别、音符判定、计分规则、生命值与胜负、音乐/谱面同步仍未实现。当前是战斗表现与接口原型，尚未嵌入网页。

准备连接玩法主体时，先阅读 **[玩法接入接口总表](../PVE_Scene_Prototype/GAMEPLAY_INTEGRATION.md)**，其中区分了已实现接口与待补功能。

首次需要构建战斗程序：在 `gateway` 运行 `npm run build:battle`，之后正常 `npm run dev`。完整用法见 [独立战斗窗口接入说明](gateway/BATTLE_INTEGRATION.md)。

---

## 目录速览（先知道东西都在哪）

| 文件夹 | 是什么 |
| --- | --- |
| `gateway/` | 中转站（Node.js）。手机网页、电脑网页都在里面，负责把手机数据转发给 Unity |
| `pics/` | 游戏视觉素材，`Logo.png` 为主菜单使用的游戏 Logo |
| `music/` | 曲库音乐与同名唱片封面（MP3 / JPG） |
| 同级目录 `../PVE_Scene_Prototype/` | 当前战斗工程，用 Unity Hub 打开；Windows 构建由网页启动 |
| `Unity_Project_MusicGame/` | 旧体感柱体 Demo，保留参考；不再由网页启动 |
| `unity/` | 与旧 Demo 基本重复的可导入脚本，不是完整 Unity 工程；日常战斗开发以 `../PVE_Scene_Prototype` 为准 |
| `phone/` | 空目录占位；实际手机网页在 `gateway/public/controller.html` |
| 同级目录 `../PVE_Scene_Magic/` | 特效来源工程；特效已迁入当前战斗工程，运行不依赖来源目录 |
| `docs/` | 各种文档：计划、需求、设计、测试、组会记录、AI 记录 |
| `test/` | 给组员练 Git 用的练习区，不要改别人的文件 |
| `tools/` | 一些辅助脚本（甘特图相关），不是游戏入口 |

---

## 第一次加入项目，做这 5 件事

1. 装好 **Node.js**（20 或更新）、**Unity Hub + Unity 6000.3.24f1**（版本以同级 `PVE_Scene_Prototype/ProjectSettings/ProjectVersion.txt` 为准，URP 17.3.0）、**GitHub Desktop**。
2. 用 GitHub Desktop 把仓库 clone 到本地（别用「下载 ZIP」）。
3. 按下面「新手三步」构建并启动战斗窗口，测试手机“释放”与调试面板。
4. 通读 `CONTRIBUTING.md`（团队协作规范，不看完别乱提交）。
5. 在 `test/` 目录建一个「你的名字.md」，练一次完整的提交→PR→合并流程。

---

## 新手三步：把项目跑起来

### 第 1 步：启动中转站

```powershell
cd gateway
npm install
npm run build:battle
npm run dev
```

已有最新战斗构建时可跳过 `build:battle`。命令行构建前关闭 PVE 工程编辑器和运行中的战斗窗口；编辑器内也可用 `PVE Environment > Common > Build Windows Battle` 构建。
看到类似 `http://192.168.x.x:8080` 就说明网关已启动，保持窗口开着。

### 第 2 步：电脑上打开操作台

用运行网关的电脑浏览器打开 `http://localhost:8080`，会看到主菜单。先点「**单人模式**」或「**双人模式**」进入选曲页，再点「**选择此曲**」，进入手机连接界面、创建房间并自动打开独立战斗窗口。模式和所选曲目一同传入本局战斗，无需先连接手机。选曲页的返回按钮或 Esc 可返回主菜单重新选择模式；未确认曲目时不会创建房间或启动战斗。

### 第 3 步：体验战斗场景，可选连接手机

- 手机与电脑连**同一个 Wi-Fi**，用手机浏览器扫码（或手动输房间码）。单人连接 P1，双人可再连接 P2。
- 手机页面只有一个大的「释放」按钮；非 iOS 会尝试自动启用体感，iOS 首次按下用于申请权限，授权后再次按下才发送施法消息。启用后约 2.5 秒发送校准请求。
- 打开战斗窗口左下角 `DEBUG +`：四场景、单双人切换、形态、受击、分数/Combo、战斗特效和返回按钮都在此面板中。
- 先选择 `PLAYER 1 / PLAYER 2` 再调试，形态、受击和特效分别作用于所选侧。魔法弹/火焰攻击该侧 Boss；护盾/治疗显示在该玩家自己的画面。单人模式禁用 P2。
- 手机点击“释放”可触发 Boss 普通受击。点击“返回主菜单”或关闭窗口可结束本次战斗。

> 局域网 HTTP 可能无法启用传感器。可停止 HTTP 网关后使用 `npm run start:https`（默认 8443），按设备要求完成证书信任和权限设置，再扫码。推荐系统浏览器。普通 Unity Editor Play 可做表现调试，但默认不打开体感 UDP 接收；手机联调使用网页启动的独立程序。

Unity 脚本、场景或资源修改后需重新构建；网页下次进入使用新版本。网页静态文件修改后刷新，网关代码修改后重启服务。网页音乐仅用于选曲试听，确认曲目后在 1 秒内渐弱停止，返回主菜单不显示播放区域。Unity 当前仅保存启动时 SongId，未接入战斗音乐播放、音乐进度或节拍同步。

## 场景与 Boss

| 场景 ID | Boss |
| --- | --- |
| `GreatHall` | Tom Riddle / 汤姆·里德尔 |
| `ForbiddenForest` | Troll / 巨怪 |
| `Chamber` | Snake / 蛇 |
| `BattleBridge` | Dementor / 摄魂怪，战损暂用正常形象 |

MinistryAtrium 已移除。切场景重建 Boss/特效，切模式停止在途特效与受击；本窗口内的两位玩家分数/Combo 保留，关闭后不保存。

## 连接体感玩法的主要接口

| 功能 | Unity 接口 |
| --- | --- |
| 体感与校准 | `PveBattleSession.MotionReceived`、`CalibrationRequested`、`TryGetMotion` |
| 分数/Combo | `session.GetPlayerStats("P1"或"P2").SetValues(score, combo)` |
| 特效 | `session.CombatVfx.Play(spell, playerId, tier)` |
| 单侧 Boss | `session.CombatVfx.GetBossHit(playerId)`、`GetBossForm(playerId)` |
| 场景/模式 | `session.SwitchScene(sceneId)`、`PveViewModeController.SetSinglePlayer(bool)` |
| 关闭测试按钮 | `PveBattleNavigation.SetDebugControlsEnabled(false)` |

在 Unity 主线程调用；玩家编号为 `P1/P2`。场景加载后重新获取 CombatVfx 引用。
这些接口不计算判定或伤害。`ResetRound()` 只重置显示分数/Combo，不是完整游戏重开。
手机 cast 暂无公开 C# 事件；网页命令暂未提供分玩家特效/计分控制，音乐时间轴也未同步。
完整字段、调用示例、事件与接入缺口见 [GAMEPLAY_INTEGRATION.md](../PVE_Scene_Prototype/GAMEPLAY_INTEGRATION.md)。

---

## 三个「屏幕」各自的角色（别搞混）

电脑端页面结构位于 `gateway/public/host.html`，主菜单样式位于 `gateway/public/menu.css`；`gateway/public/arcane.css` 统一主菜单、双人房间与选曲页的金紫魔法主题，包括 Logo 页头、金边按钮、魔法阵和玩家连接状态。选曲布局和手机端样式位于 `gateway/public/styles.css`。Logo 通过网关的 `/pics/Logo.png` 加载，保留原文件比例和透明背景。修改网关资源路由后，需要重启 `npm run dev` 并刷新网页。

| 屏幕 | 是谁 | 干什么 | 有没有要看的界面 |
| --- | --- | --- | --- |
| 电脑网页 | 操作台 | 选模式、看二维码、看谁连上了 | 有（主菜单 / 房间） |
| 手机网页 | 手柄 | 体感输入 + 一个释放键 | 没有，就一个按钮 |
| Unity 画面 | 游戏本体 | 所有玩家要看的东西都在这里 | 有 |

记住一句话：**手机是手柄、电脑网页是遥控器、Unity 是电视**。

---

## 常见问题（先看这里，再问人）

- **手机打不开地址**：手机和电脑是不是同一个 Wi-Fi？Windows 防火墙要允许 Node.js 通过「专用网络」。
- **手机连上了，但没体感**：用安卓自带的 Chrome，**不要**在微信里打开；换网络后要**重启网关重新扫码**（旧二维码会失效）。
- **端口被占用**：`$env:PORT="8083"` 换个端口再跑；有残留进程时 `npm run stop`。
- **需要魔杖姿态映射参考**：旧 Demo 的 `CylinderMotionController.DeviceOrientationToQuaternion` 可供参考，当前 PVE 尚未接入此映射；不要同时启动旧 Demo 的 UDP 接收器。
- **没有手机想先测试**：另开一个终端跑：
  ```powershell
  $env:GATEWAY_URL = "ws://127.0.0.1:8080/ws"
  npm run simulate
  ```

---

## 怎么一起改代码（协作流程）

> 详细规范看 `CONTRIBUTING.md`；命令行教程看 `docs/GitHub项目协作与Git终端操作指南.md`。下面是极简版。

**每天开始**：切到 `main` → Fetch → Pull（先拿到别人最新的）→ 建自己的分支（如 `feature/加一个功能`）。

**改完提交**：
1. 提交信息写清楚，格式 `feat: xxx` / `fix: xxx` / `docs: xxx`（别写「改了」「最终版」）。
2. Push 分支 → 发起 Pull Request（PR）。
3. 找另一个组员 Review 并 Approve，再 `Squash and merge` 合回 `main`。

**三条红线**：
- 别直接往 `main` 推代码；
- 别 force push；
- 别提交密码、密钥、`node_modules`、Unity 的 `Library` 缓存。

---

## 更多说明文档

| 文档 | 讲什么 |
| --- | --- |
| `CONTRIBUTING.md` | 团队协作规范：分支、提交、PR、审核、文件存放、AI 使用 |
| `DEVELOPMENT_PLAN.md` | 开发环境清单、阶段计划、通信协议、测试与风险 |
| `docs/GitHub项目协作与Git终端操作指南.md` | Git / GitHub 命令行操作入门到进阶 |
| `Unity_Project_MusicGame/Assets/MusicGameMotionDemo/README.md` | Unity 体感 Demo 的用法和调参 |
| [当前战斗工程 README](../PVE_Scene_Prototype/README.md) | Unity 运行、场景、目录与验证入口 |
| [玩法接口总表](../PVE_Scene_Prototype/GAMEPLAY_INTEGRATION.md) | 已有接口、协议字段、生命周期、待补功能 |
| [战斗特效接入](../PVE_Scene_Prototype/COMBAT_VFX_INTEGRATION.md) | 分玩家播放特效及调试方法 |

构建后可在 gateway 执行 `npm run test:battle`（实际程序联调）与 `npm run test:battle-ui`（无头 Edge 网页流程，不截图）。
旧 Unity 的 Library/Temp/Logs、gateway/.battle-test 和 tools/__pycache__ 为生成数据；node_modules 是可重装运行依赖，不与源码混淆。
