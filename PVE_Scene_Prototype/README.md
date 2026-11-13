# PVE Scene Prototype

Rhythm Wand 当前的 Unity 战斗表现工程，由同级 `rhythm-wand-new-UI` 网页启动独立 Windows 窗口。
Unity `6000.3.24f1`，URP `17.3.0`，Universal Renderer，Linear 色彩空间。

## 当前场景与功能

场景目录：`Assets/PVEEnvironment/Scenes/`。

| 场景 ID | 场景文件 | Boss |
| --- | --- | --- |
| `GreatHall` | `PVE_Environment_Prototype.unity` | Tom Riddle |
| `ForbiddenForest` | `PVE_ForbiddenForest_Prototype.unity` | Troll / 巨怪 |
| `Chamber` | `PVE_Chamber_Prototype.unity` | Snake / 蛇 |
| `BattleBridge` | `PVE_BattleBridge_Prototype.unity` | Dementor / 摄魂怪 |

MinistryAtrium 已移除。四场景支持单人全屏、双人左右分屏及正常/战损 Boss；摄魂怪战损暂用正常动画。
双人运行时创建 P2 Boss，两个玩家 Layer 与相机隔离，形态、受击和特效互不干扰。单人只显示 P1，Snake 额外向下偏移 0.25 个单位。

已实现独立得分/Combo HUD、金色中央分隔线、魔法弹/火焰/护盾/治疗特效和简约调试面板。
HUD 使用 Cinzel Decorative Bold 的 TextMeshPro SDF 字体；治疗十字为不重叠网格，透明度一致。
尚未实现魔杖模型与动作识别、音符判定、计分规则、生命值与胜负结算、统一音乐时钟。

## 打开与运行

1. Unity Hub 打开本目录，导入和编译完成后直接打开上述任一场景，进入 Play。
2. 左下角 `DEBUG +` 打开全部测试按钮；用 `PLAYER 1 / PLAYER 2` 选择形态、受击、分数/Combo 和特效的目标侧。
3. 四色 `BOLT / FIRE` 指向所选侧 Boss；`SHIELD / HEAL / SHIELD HIT` 显示在所选玩家的画面上。
4. `STOP SELECTED / STOP ALL VFX` 停止单侧/双方特效；单人模式禁用 P2。

普通 Editor Play 可做本地表现调试，但默认不接收网关 UDP。手机联调使用网页启动的独立程序。
场景/模式切换、形态、攻击和返回主菜单按钮均在 DEBUG 面板中。

Unity 构建菜单：`PVE Environment > Common > Build Windows Battle`。
或关闭本工程编辑器和运行中的战斗程序，在 `../rhythm-wand-new-UI/gateway` 执行：

```powershell
npm install
npm run build:battle
npm run dev
```

在网关电脑打开 `http://localhost:8080`，选择单人/双人后进入选曲页，确认曲目后显示手机连接界面，同时启动 `Builds/Windows/PVEBattle.exe`。
Unity 修改后重新构建；分发需包含整个 `Builds/Windows` 目录。默认窗口 1600×900，可调整大小，HUD 参考分辨率 1920×1080。
Common 菜单中的 `Prepare Combat VFX`、`Prepare Crisp HUD Font` 可准备特效和字体配置，构建工具会检查相关资源。

## 接入玩法主体

以 **[GAMEPLAY_INTEGRATION.md](GAMEPLAY_INTEGRATION.md)** 为接口总表，包含输入字段、公开方法、生命周期、联网边界和待补功能。

```csharp
using PveEnvironment;
using RhythmWand.GameplayVFX;

// Unity 主线程，场景完成加载后。
var session = PveBattleSession.Instance;
if (session != null && !session.Loading && session.CombatVfx != null)
{
    session.GetPlayerStats("P1").SetValues(1200L, 10);
    session.CombatVfx.Play(SpellVfxId.RuneBeam, "P1", BurstDamageTier.White);
}
```

玩法负责判定和计算；以上仅更新显示和播放效果。特效命中会自动触发本项目的 Boss 受击预览，避免再手动重复触发。
分数在同一战斗窗口内跨场景/模式保留，关闭后不保存；`session.ResetRound()` 仅清空双方分数/Combo，不负责重置歌曲、Boss、特效或其他玩法状态。

## 目录

| 路径 | 内容 |
| --- | --- |
| `Assets/PVEEnvironment/BossPreview/` | Boss 动画/形态/受击、战斗会话、HUD 和调试 UI |
| `Assets/PVEEnvironment/CombatVFX/Runtime/` | 双人独立 Boss 与特效适配器 |
| `Assets/GameplayVFX/Runtime/` | 独立特效实现、服务接口、对象池 |
| `Assets/GameplayVFX/Resources/GameplayVFX/Configs/` | 当前运行的四个特效配置 |
| `Assets/GameplayVFX/Shaders/` | 特效着色器，构建时显式保留 |
| `Assets/PVEEnvironment/Background/`、`VFX/`、`Lighting/` | 场景背景、环境效果和灯光配置 |
| `Assets/PVEEnvironment/Resources/`、`Assets/TextMesh Pro/` | HUD 字体、装饰和 TMP 基础资源 |
| `Assets/PVEEnvironment/Editor/` | 场景维护、验证和构建工具 |

特效来自同级 `PVE_Scene_Magic`，已迁入并在本工程修改；调整当前效果应编辑本工程配置，修改来源工程不会自动同步。
原环境维护菜单可能重新生成对象或覆盖手调参数，日常直接打开已有场景即可。

## 验证与进一步说明

- `PveEnvironment.Editor.PveCombatVfxValidation.Run`：四场景、单/双人、独立命中、屏幕隔离、对象回收、真实按钮点击。
- `PveEnvironment.Editor.PveBattleNavigationValidation.Run`：HUD、数值输入、导航、形态与旧受击控件回归。
- 两个验证入口以 Unity 批处理 `-executeMethod` 运行，不传 `-quit`；完成后自动退出，无须截图。
- `PveEnvironment.Editor.PveStandaloneBuild.Build`：Windows 构建，可加 `-quit`；日志成功标记 `PVE_WINDOWS_BUILD_SUCCEEDED`。
- 网关联调：构建后在 `gateway` 运行 `npm run test:battle` 和 `npm run test:battle-ui`。

[玩法接口](GAMEPLAY_INTEGRATION.md) · [特效接入](COMBAT_VFX_INTEGRATION.md) · [场景资源维护说明](Assets/PVEEnvironment/Documentation/PVE_Environment_README.md) · [网页启动说明](../rhythm-wand-new-UI/gateway/BATTLE_INTEGRATION.md)
