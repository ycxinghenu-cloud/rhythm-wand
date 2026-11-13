# 战斗特效接入

来源：`../PVE_Scene_Magic/Assets/GameplayVFX`。原项目保持不变。

## 调试操作

进入任一战斗场景，打开 `DEBUG`，使用 `PLAYER 1 / PLAYER 2` 选择目标侧。
选择同时作用于形态切换、原有受击按钮、分数/Combo 和新增特效按钮。

- `PURPLE / MAGENTA / YELLOW / WHITE BOLT`：四档魔法弹，命中后目标侧 Boss 闪红、颤动。
- `FIRE`：火球飞行、命中燃烧，目标侧 Boss 连续闪红；不叠加旧火焰粒子。
- `SHIELD`、`HEAL`：所选玩家自己的屏幕效果。
- `SHIELD HIT`：所选玩家护盾涟漪/裂纹，护盾过期时自动补建以便预览。
- `STOP SELECTED`：立即停止所选玩家特效及受击反馈。
- `STOP ALL VFX`：立即停止双方特效及受击反馈。

双人模式双方可同时施法。单人模式关闭 P2 Boss 与屏幕特效，禁用 P2 选择。
模式切换时清理在途特效；切场景时释放旧场景特效并重新绑定，不清空得分。
调试面板沿用简约灰色样式，默认收起；`SetDebugControlsEnabled(false)` 可整体隐藏。

## 当前项目的调用入口

在 Unity 主线程、场景加载完成后调用：

```csharp
using PveEnvironment;
using RhythmWand.GameplayVFX;

var combat = PveBattleSession.Instance.CombatVfx;
var bolt = combat.Play(SpellVfxId.RuneBeam, "P1", BurstDamageTier.White);
combat.Play(SpellVfxId.FireZone, "P2");
combat.Play(SpellVfxId.Protego, "P1");
combat.PlayShieldHit("P1");
combat.Play(SpellVfxId.Heal, "P2");
combat.StopPlayer("P2");
combat.StopAll();
```

`Play` 返回 `SpellVfxHandle`；加载期间及单人模式请求 P2 返回无效句柄。
有效玩家编号仅为 `P1`、`P2`。同一玩家的火焰/护盾/治疗重复点击会替换旧实例；魔法弹可叠加。

底层仍保留 `combat.Bridge`、`ISpellVfxService` 和 `SpellVfxRequest`：
`TryBuildRequest(spell, 1或2, out request)` 后可调整 `sizeScale`、`durationScale`、`intensity`、
`playbackSpeed`、`overrideColor/color` 等参数。
直接走 Bridge 的自定义请求仅播放特效，不自动加入当前适配器的 Boss 受击联动及玩家停止追踪。
需要这些行为时，通过 `PveBattleVfxController.Play`，或扩展该方法的请求构造部分。

`VfxStarted / VfxImpact / VfxFinished` 是表现事件。当前适配器只把自己发出的魔法弹/火焰命中
关联到红色蒙版和颤动，不计算伤害、治疗、护盾减伤、节奏判定、得分或 Combo。
火焰连续闪红沿用 `PveBossHitFeedback` 的 6 次预览序列，不能充当正式持续伤害计时器。

## 资源与实现

- `Assets/GameplayVFX/Runtime`：独立特效实现、对象池和请求接口。
- `Assets/GameplayVFX/Resources/GameplayVFX/Configs`：从源项目迁入的四个配置资产，保留调好的参数。
- `Assets/GameplayVFX/Shaders`：四个特效 Shader。
- `Assets/PVEEnvironment/CombatVFX/Runtime/PveBattleVfxController.cs`：玩家隔离、Boss 克隆、模式切换和预览受击联动。
- `PveCombatVfxBridge.cs`：两名玩家各自的目标、相机、施法锚点和屏幕 Canvas。

每个场景加载后建立 `PVE_Environment/CombatVFX`；在原 Boss 同级创建 `BossVideoPreview_P2`。
两个 Boss 共用帧图片和材质资源，但拥有独立 SpriteRenderer、动画器、形态、受击组件和粒子。
相机分别只渲染 `PVE_Player1VFX` / `PVE_Player2VFX` 对应的 Boss 和战斗特效。
目标锚点根据各 Boss 当前包围盒更新，兼容 Snake 单人位置偏移。

`PVE Environment > Common > Prepare Combat VFX` 配置玩家 Layer 和构建所需 Shader。
Windows 构建工具自动执行此准备步骤。未迁入旧场景安装器，避免重新生成场景、恢复 MinistryAtrium
或覆盖源项目手调过的火焰参数。

## 功能验证入口

- `PveEnvironment.Editor.PveCombatVfxValidation.Run`：四场景、两玩家独立命中、同时施法、屏幕隔离、
  调试按钮真实射线点击、单/双人切换、停止与回收、不影响分数。
- `PveEnvironment.Editor.PveBattleNavigationValidation.Run`：原 HUD、数值输入、形态、攻击和导航回归验证。
- `PveEnvironment.Editor.PveStandaloneBuild.Build`：更新 `Builds/Windows/PVEBattle.exe`。
