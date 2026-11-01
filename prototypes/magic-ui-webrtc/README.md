# 律动魔杖 Rhythm Wand

> 本目录是独立的魔法 UI 试玩版，保留对应的 Unity 原型，不替换仓库根目录的主工程。试玩时双击本目录的 `启动网页界面.cmd`，Unity Hub 也要打开本目录内的 `Unity_Project_MusicGame`。连接服务使用 TCP 8766，不能与仓库根目录或其他副本的连接服务同时运行；启动前先停止另一份服务。

用手机当「魔杖」的双人体感节奏游戏。两名玩家站在同一台电脑前，各拿一部手机挥动，配合音乐一起打 Boss（魔法决斗主题）。

**现在做到哪一步**：已经跑通「手机体感 → 电脑画面」这条主线——手机怎么晃，电脑画面里对应的「魔杖柱体」就怎么动。正式的玩法（音符、判定、Boss 战斗）还在开发中，Unity 里目前是用于验证体感的柱体 Demo。

---

## 目录速览（先知道东西都在哪）

| 文件夹 | 是什么 |
| --- | --- |
| `gateway/` | 原有电脑和手机 UI 页面；保留样式、素材与曲库。旧 Node 启动入口已转到新的 Python 服务 |
| `browser/` | Python 本地连接服务、HTTPS 隧道与局域网 WebRTC；转成原有数据格式后通过本机 UDP 发给 Unity |
| `pics/` | 游戏视觉素材，`Logo.png` 为主菜单使用的游戏 Logo |
| `music/` | 曲库音乐与同名唱片封面（MP3 / JPG） |
| `Unity_Project_MusicGame/` | 真正的 Unity 游戏工程，用 Unity Hub 打开它 |
| `unity/` | 另一份可导入的演示脚本（新手先忽略，日常以 `Unity_Project_MusicGame` 为准） |
| `docs/` | 各种文档：计划、需求、设计、测试、组会记录、AI 记录 |
| `test/` | 给组员练 Git 用的练习区，不要改别人的文件 |
| `tools/` | 一些辅助脚本（甘特图相关），不是游戏入口 |

---

## 第一次加入项目，做这 5 件事

1. 装好 **Python 3.12 x64**（勾选 Add python.exe to PATH）、**Unity Hub + Unity 6.3 LTS**（版本号看 `Unity_Project_MusicGame/ProjectSettings/ProjectVersion.txt`）、**GitHub Desktop**（推荐，比命令行好上手）。启动新版连接不需要 Node.js。
2. 用 GitHub Desktop 把仓库 clone 到本地（别用「下载 ZIP」）。
3. 按下面「新手三步」把项目跑起来，亲眼看到手机控制柱体。
4. 通读 `CONTRIBUTING.md`（团队协作规范，不看完别乱提交）。
5. 在 `test/` 目录建一个「你的名字.md」，练一次完整的提交→PR→合并流程。

---

## 新手三步：把项目跑起来

### 第 1 步：连接同一网络并启动服务

先让电脑和两部手机连接同一个可互通的 Wi-Fi 或热点。例如，P1 的 iPhone 开热点，电脑和 P2 手机连接这个热点，P1 自己使用 Safari。

双击项目根目录的 **`启动网页界面.cmd`**。首次运行会安装 Python 依赖，然后启动本地服务和包内的 `cloudflared.exe`。等待显示 `Magic UI: http://127.0.0.1:8766/`，电脑浏览器会自动打开原来的 UI。窗口报错时先解决报错，不要使用以前的二维码。

这一步只启动网页和网络服务，Unity 游戏在第 3 步启动。换网络后需要重启此服务。

### 第 2 步：电脑上打开操作台

电脑浏览器打开 `http://127.0.0.1:8766/`，点原来的「**双人对战**」按钮，屏幕会显示一个房间码和二维码。按钮名称、布局和视觉素材保持不变。

手机二维码对应真实的 `https://…trycloudflare.com/controller.html?…` 入口。HTTPS 隧道没有就绪时不会生成 HTTP 手机二维码。电脑本机的操作台使用 HTTP 不影响手机端的 HTTPS。

### 第 3 步：手机当手柄 + 打开 Unity

- Unity Hub 打开**本目录里的** `Unity_Project_MusicGame`，打开 `Assets/Scenes/MotionMappingDemo.unity`，点 Play。先关闭其他版本的游戏，避免争用 UDP 5005。
- 两台手机依次扫描**同一个二维码**，iPhone 用 Safari，安卓用支持传感器和 WebRTC 的 Chrome。首先成功启用连接的手机分配 P1，第二部为 P2；不支持只输入房间码加入。
- iPhone 点击手机页面**中央的大按钮**，允许使用动作与方向传感器。无需安装或手动信任证书；安卓按浏览器的实际权限提示操作。
- 手机保持舒适握姿，轻轻转动以提供有效数据；连接后按原逻辑进行约 2.5 秒的初始校准。电脑显示 P1/P2「动作已连接」，Unity 对应魔杖能跟随，即完成配对。
- 电脑按 C / V 可分别重新校准 P1 / P2（沿用原 Unity 控制）。结束时先退出 Unity Play，再双击 **`停止网页连接.cmd`**。

> 说明：释放按钮的按下和松开事件通过可靠的局域网通道送到 Unity 的 UDP 入口；原 Unity Demo 尚未处理施法事件，本次没有添加施法玩法或更改旋转、平移算法。详细配对及排障见 `browser/README.md`。

---

## 三个「屏幕」各自的角色（别搞混）

电脑端页面结构位于 `gateway/public/host.html`，主菜单样式位于 `gateway/public/menu.css`；`gateway/public/arcane.css` 统一主菜单、双人房间与选曲页的金紫魔法主题，包括 Logo 页头、金边按钮、魔法阵和玩家连接状态。选曲布局和手机端样式位于 `gateway/public/styles.css`。Logo 通过本地服务的 `/pics/Logo.png` 加载，保留原文件比例和透明背景。修改服务资源路由后，需要重新运行 `启动网页界面.cmd` 并刷新网页。

| 屏幕 | 是谁 | 干什么 | 有没有要看的界面 |
| --- | --- | --- | --- |
| 电脑网页 | 操作台 | 选模式、看二维码、看谁连上了 | 有（主菜单 / 房间） |
| 手机网页 | 手柄 | 体感输入 + 一个释放键 | 没有，就一个按钮 |
| Unity 画面 | 游戏本体 | 所有玩家要看的东西都在这里 | 有 |

记住一句话：**手机是手柄、电脑网页是遥控器、Unity 是电视**。

---

## 常见问题（先看这里，再问人）

- **手机打不开地址**：确认电脑的 HTTPS 隧道启动成功，两端都能上网，并扫描当前二维码。不要再用旧的 `http://局域网IP:8080` 手机链接。
- **网页打开但动作连不上**：确认手机和电脑局域网互通；校园网可能隔离设备，可改用手机热点。首次需要放行 Python 时，右键项目根目录的 `允许手机局域网连接.cmd`，选择「以管理员身份运行」，然后重新连接。不要关闭整个防火墙。
- **手机没有体感**：iPhone 用 Safari，安卓用 Chrome，先允许传感器权限，不要在微信内置浏览器运行。页面打开不代表动作已连通；电脑要显示「动作已连接」。
- **换网络或重启服务后不跟随**：退出 Unity Play，重启连接服务，再重新 Play、刷新电脑页面、手机重扫新二维码。每次服务启动会产生新房间和访问令牌。
- **端口被占用**：本服务使用 TCP 8766、Unity 使用本机 UDP 5005。先停止另一个原型的服务及游戏；`停止网页连接.cmd` 只停止本目录记录的服务进程。
- **柱体方向反了**：改 Unity 里 `CylinderMotionController.DeviceOrientationToQuaternion` 的轴映射，**不要**改网关协议。
- **没有手机想先验证网络**：可按 `browser/README.md` 运行隔离回归测试。旧 `gateway/simulate-two-players.mjs` 基于已经停用的 Node 协议，不再作为新版启动或试玩入口。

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
