# 律动魔杖 Rhythm Wand

用手机当「魔杖」的双人体感节奏游戏。两名玩家站在同一台电脑前，各拿一部手机挥动，配合音乐一起打 Boss（魔法决斗主题）。

**现在做到哪一步**：已经跑通「手机体感 → 电脑画面」这条主线——手机怎么晃，电脑画面里对应的「魔杖柱体」就怎么动。正式的玩法（音符、判定、Boss 战斗）还在开发中，Unity 里目前是用于验证体感的柱体 Demo。

---

## 目录速览（先知道东西都在哪）

| 文件夹 | 是什么 |
| --- | --- |
| `gateway/` | 中转站（Node.js）。手机网页、电脑网页都在里面，负责把手机数据转发给 Unity |
| `pics/` | 游戏视觉素材，`Logo.png` 为主菜单使用的游戏 Logo |
| `music/` | 曲库音乐与同名唱片封面（MP3 / JPG） |
| `Unity_Project_MusicGame/` | 真正的 Unity 游戏工程，用 Unity Hub 打开它 |
| `unity/` | 另一份可导入的演示脚本（新手先忽略，日常以 `Unity_Project_MusicGame` 为准） |
| `docs/` | 各种文档：计划、需求、设计、测试、组会记录、AI 记录 |
| `test/` | 给组员练 Git 用的练习区，不要改别人的文件 |
| `tools/` | 一些辅助脚本（甘特图相关），不是游戏入口 |

---

## 第一次加入项目，做这 5 件事

1. 装好 **Node.js**（20 或更新）、**Unity Hub + Unity 6.3 LTS**（版本号看 `Unity_Project_MusicGame/ProjectSettings/ProjectVersion.txt`）、**GitHub Desktop**（推荐，比命令行好上手）。
2. 用 GitHub Desktop 把仓库 clone 到本地（别用「下载 ZIP」）。
3. 按下面「新手三步」把项目跑起来，亲眼看到手机控制柱体。
4. 通读 `CONTRIBUTING.md`（团队协作规范，不看完别乱提交）。
5. 在 `test/` 目录建一个「你的名字.md」，练一次完整的提交→PR→合并流程。

---

## 新手三步：把项目跑起来

### 第 1 步：启动中转站

```powershell
cd gateway
npm install
npm run dev
```

看到类似 `http://192.168.x.x:8080` 就说明成功了。保持这个窗口开着。

### 第 2 步：电脑上打开操作台

用电脑浏览器打开上面那个地址，会看到主菜单。点「**双人对战**」，屏幕会显示一个**房间码**和一个**二维码**。

### 第 3 步：手机当手柄 + 打开 Unity

- 两台手机连**同一个 Wi-Fi**，用手机浏览器扫码（或手动输房间码）。第一台进来是 P1，第二台是 P2。
- 手机页面**不需要点任何东西**：它就是个纯手柄，会自动连接、自动开启体感、自动校准，屏幕上只有一个大的「释放」按钮。
- Unity Hub 打开 `Unity_Project_MusicGame`，菜单栏点 `MusicGame > Motion Demo > Create or Open Demo Scene`，再点 Play。
- 挥动手机，电脑画面里的柱体跟着转，就成功了。

> 说明：手机端那个「释放」按钮是给后面 Boss 战用的，现在柱体 Demo 阶段按不按都不影响。iPhone 首次打开可能需要点一下释放按钮来授权体感传感器（安卓自动）。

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
- **柱体方向反了**：改 Unity 里 `CylinderMotionController.DeviceOrientationToQuaternion` 的轴映射，**不要**改网关协议。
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
