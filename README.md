# Rhythm Wand · 网页主界面与 Unity 战斗场景

本分支将当前网页项目和 Unity 战斗工程放在同一仓库、同一分支中，保留原有 Git 历史。两个项目必须保持同级，网页通过相对路径构建并启动独立的 Unity Windows 战斗窗口。

| 目录 | 内容与入口 |
| --- | --- |
| [rhythm-wand-new-UI/](rhythm-wand-new-UI/README.md) | 网页主菜单、选曲、手机体感页面、Node.js 网关及战斗窗口启动器；同时保留旧体感 Demo 和项目资料 |
| [PVE_Scene_Prototype/](PVE_Scene_Prototype/README.md) | 当前 Unity 战斗工程：四个场景、单/双人模式、Boss 正常/战损形态、独立得分与 Combo、受击和战斗特效 |
| `.github/` | 仓库级 Pull Request 模板 |

## 启动

Windows 上安装 Node.js 20+、Unity Hub 和 Unity `6000.3.24f1`（含 Windows 构建支持）。在仓库根目录执行：

```powershell
cd rhythm-wand-new-UI/gateway
npm install
npm run build:battle
npm run dev
```

构建前关闭此工程的 Unity 编辑器与战斗窗口。若 Unity 安装位置不同，先设置 `UNITY_EDITOR_PATH` 为编辑器可执行文件路径。

浏览器打开 `http://localhost:8080`，先选择单人或双人模式，再选择曲目；确认曲目后进入手机连接界面，同时启动战斗窗口。选曲页可返回主菜单重新选择模式。直接编辑战斗场景时，在 Unity Hub 中添加 `PVE_Scene_Prototype`。修改 Unity 内容后重新构建。

## 接入与维护

- [玩法接口总表](PVE_Scene_Prototype/GAMEPLAY_INTEGRATION.md)：两名玩家独立的分数/Combo、体感输入、Boss 形态/受击、特效和会话接口。
- [网页与独立战斗窗口集成](rhythm-wand-new-UI/gateway/BATTLE_INTEGRATION.md)：启动参数、网关消息与联调步骤。
- [战斗特效接入](PVE_Scene_Prototype/COMBAT_VFX_INTEGRATION.md)。
- [团队协作规范](rhythm-wand-new-UI/CONTRIBUTING.md)：文中原网页仓库的路径均以 `rhythm-wand-new-UI/` 为起点。

当前完成战斗表现和接入接口；音符判定、动作识别、计分规则、生命值与胜负、音乐时间同步仍需后续接入。

仓库包含两个工程的源码、场景、素材、Unity `.meta`、Packages、ProjectSettings、工具和文档。`Library`、`node_modules`、日志、个人配置、证书和生成的 `Builds` 不入库，首次使用需安装依赖并构建。特效来源工程 `PVE_Scene_Magic` 与工程外的原始视频未包含，已有最终素材足以运行；素材重新生成工具可能需要另行提供原始视频。
