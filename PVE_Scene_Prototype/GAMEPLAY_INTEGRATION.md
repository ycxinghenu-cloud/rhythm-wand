# 体感玩法与战斗表现接入接口

本说明按当前源码核对。“已实现”是实际可用 API；“待补充”尚无相应协议或完整玩法实现。
主要模块：`rhythm-wand-new-UI` 的手机/网页/网关，以及 `PVE_Scene_Prototype` 的 Unity 战斗表现。

## 1. 数据流与职责

```text
手机 controller.js → WebSocket /ws → gateway/server.mjs → 本机 UDP → PveBattleSession
                                                                      ↓
                                                    后续玩法：姿态映射、动作识别、音符判定
                                                                      ↓
                                      GetPlayerStats / CombatVfx / Boss 形态与受击

网页 host.js → WebSocket /ws → BattleLauncher → 独立 Unity 窗口
                                              ↔ 战斗命令/状态
```

玩法应输出“哪位玩家、判定结果、累计分数、Combo、应播放的技能”。表现层不计算命中窗口、伤害、回血、护盾减伤或胜负。
双人目前是两个独立表现区域，并不意味着已有 PVP 规则或两个独立 Boss 生命值系统。

## 2. 输入接口：PveBattleSession

源码：[PveBattleSession.cs](Assets/PVEEnvironment/BossPreview/PveBattleSession.cs)，命名空间 `PveEnvironment`。

| 接口 | 当前行为 |
| --- | --- |
| `PveBattleSession.Instance` | 自动创建、跨场景保留的当前会话 |
| `MotionReceived += Action<MotionInput>` | 接受新体感包后在 Unity 主线程通知 |
| `CalibrationRequested += Action<string>` | 校准请求，参数为 `P1/P2`；未执行姿态归零算法 |
| `TryGetMotion(playerId, out sample)` | 读取该玩家最近一次接受的体感包 |
| `Mode / RoomId / SongId / CurrentSceneId / Loading` | 模式、房间、启动时歌曲标识、当前场景与加载状态，只读 |
| `ConnectedPlayers` | 当前模式下最近约 3 秒收到状态/体感更新的玩家数，不是每玩家采样有效性 API |
| `SwitchScene(sceneId)` | 异步切换四个已登记场景；无效、重复或加载期间的请求被忽略 |
| `ReturnToMenu()` | 独立窗口退出；编辑器退出 Play |

手机每秒尝试发送 60 次体感包，网关上限每玩家每秒 90 次；实际到达频率受浏览器/网络影响。
Unity 过滤房间、玩家和非递增 `seq`，单人模式丢弃 P2 输入。

| MotionInput 字段 | 含义 |
| --- | --- |
| `playerId`、`roomId` | 网关分配的 `P1/P2` 和房间编号 |
| `seq` | 手机递增序号（C# `long`），用于丢弃旧包 |
| `clientTimestamp`、`serverTimestamp` | 手机发送、网关转发时的毫秒时间戳，设备时钟未同步 |
| `alpha / beta / gamma`、`screenAngle` | 浏览器设备姿态角与屏幕方向，尚未转换为 Unity 魔杖朝向 |
| `rotationRate.alpha/beta/gamma` | 设备旋转速率 |
| `acceleration.x/y/z/available` | 去重力加速度；原始线性值缺失时，手机代码尝试用含重力值减去低通估计的重力 |
| `accelerationIncludingGravity.x/y/z` | 含重力加速度 |

向量对象可能缺失，应判空；只有 `acceleration.available` 被当前转发链明确赋值。
`TryGetMotion` 成功不代表数据新鲜或传感器可用：玩法应在事件到达时记录 Unity 本地时间，做每玩家超时处理。
单人模式隐藏的 P2 缓存可能仍在，读取时同时检查模式。不要把手机时间戳直接当成 Unity DSP/节拍时钟。

订阅示例（在战斗场景中挂载，Start 时会话应已创建）：

```csharp
using PveEnvironment;
using UnityEngine;

public sealed class GameplayInputAdapter : MonoBehaviour
{
    private PveBattleSession session;
    private void Start()
    {
        session = PveBattleSession.Instance;
        if (session == null) return;
        session.MotionReceived += OnMotion;
        session.CalibrationRequested += OnCalibration;
    }
    private void OnMotion(PveBattleSession.MotionInput input)
    {
        if (session.Loading) return;
        // 交给玩法：记录到达时间、姿态映射、动作识别；按 input.playerId 隔离。
        // 不要把每个 motion 包当作一次攻击。
    }
    private void OnCalibration(string playerId)
    {
        // 玩法记录基准朝向，清理该玩家的位移/速度估计。
    }
    private void OnDestroy()
    {
        if (session == null) return;
        session.MotionReceived -= OnMotion;
        session.CalibrationRequested -= OnCalibration;
    }
}
```

普通 Editor Play/直接双击 exe 默认没有网关启动参数，不创建输入 UDP socket。
手机联调使用网页启动的独立程序；编辑器直接收体感需要另加可配置的输入启动方式。

## 3. 得分与 Combo

源码：[PveBattleStats.cs](Assets/PVEEnvironment/BossPreview/PveBattleStats.cs)。

```csharp
var session = PveBattleSession.Instance;
var stats = session.GetPlayerStats("P1"); // P2 同理
stats.SetValues(1200L, 10);              // 写总分和当前 Combo，不是增量
stats.SetScore(1500L);
stats.SetCombo(0);
stats.ResetRound();                     // 只清空 P1
session.ResetRound();                   // 只清空双方得分/Combo
```

`Score` 为 `long`，`Combo` 为 `int`；负数钳制为 0。`Changed(long score, int combo)` 仅在数值变化时触发。
HUD 已订阅，无须直接改 TMP 文本。`session.Stats`、`PlayerOneStats` 都是 P1，`PlayerTwoStats` 为 P2。
无效 ID 抛出 `ArgumentException`。数据跨模式和场景保留，仅存于当前进程，不自动保存到网页或磁盘。
`ResetRound()` 不是完整重开接口，音乐、谱面、Boss、特效和玩法状态需由玩法分别重置。

## 4. 分玩家 Boss 与特效

源码：[PveBattleVfxController.cs](Assets/PVEEnvironment/CombatVFX/Runtime/PveBattleVfxController.cs)。

| 接口 | 用途 |
| --- | --- |
| `session.CombatVfx.Play(spell, playerId, tier)` | 播放并跟踪所选玩家特效；魔法弹/火焰命中后自动联动受击预览 |
| `CanPlay(playerId)` | Boss 是否启用且不在加载中 |
| `PlayShieldHit(playerId)` | 调试用护盾受击；旧护盾过期时自动创建新护盾 |
| `StopPlayer(playerId)` / `StopAll()` | 停止所选/双方特效与受击反馈 |
| `GetActiveEffectCount(playerId)` / `ActiveEffectCount` | 当前适配器跟踪的活动特效数量 |
| `GetBossHit(playerId)` / `GetBossForm(playerId)` | 获取指定侧受击/形态组件 |

```csharp
using RhythmWand.GameplayVFX;

var session = PveEnvironment.PveBattleSession.Instance;
if (session != null && !session.Loading && session.CombatVfx != null)
{
    var combat = session.CombatVfx;
    combat.Play(SpellVfxId.RuneBeam, "P1", BurstDamageTier.White);
    combat.Play(SpellVfxId.FireZone, "P2");
    combat.Play(SpellVfxId.Protego, "P1");
    combat.Play(SpellVfxId.Heal, "P2");
    combat.GetBossForm("P1").SetDamagedForm();
}
```

`SpellVfxId`：`RuneBeam / FireZone / Protego / Heal`。
`BurstDamageTier`：`DarkPurple / Magenta / BrightYellow / White`，当前只选择颜色，没有伤害倍率。
`Play` 返回 `SpellVfxHandle`；加载期间或单人请求 P2 返回无效句柄。
同一玩家的火焰/护盾/治疗重新播放会替换其旧实例，魔法弹可并存；双方不互相替换。

受击组件：`PlayNormalAttack()`、`PlayFireAttack()`、`PlayFireAttack(false)`、`StopFeedback()`。
参数 false 仅复用连续闪红/颤动，不播放旧火焰。新魔法弹/火焰已联动受击，勿再重复调用。
可读取 `IsFlashing / IsBurning / DeliveredHitCount`，最后一项是预览受击次数，不是扣血量。

形态组件：`SetNormalForm()`、`SetDamagedForm()`、`ToggleForm()`，读取 `IsDamaged / UsesNormalForDamaged`。
当前形态通过显式调用转换，没有按时间或血量自动转换规则。直接取得 P2 组件不会检查单人模式，调用方需自行检查。

## 5. 底层特效服务

[接口契约](Assets/GameplayVFX/Runtime/Core/SpellVfxContracts.cs)位于 `RhythmWand.GameplayVFX` 命名空间。
`session.CombatVfx.Bridge.Service` 实现 `ISpellVfxService`：

- `Play(request)`、`SetIntensity(handle, intensity)`、`Retarget(handle, target)`。
- `PlayShieldHit(handle, worldHitPosition, strength)`、`Stop(handle, stopMode)`。
- `VfxStarted / VfxImpact / VfxFinished` 事件携带 `Handle / SpellId / RequestId / Position`，没有 PlayerId；需按请求/句柄保存玩家映射。

`Bridge.TryBuildRequest(spellId, 1或2, out request)` 提供对应相机、目标、施法锚点、屏幕 Canvas 和 Layer。
可调整 `sizeScale / durationScale / intensity / playbackSpeed / overrideColor / color / burstDamageTier / requestId`。
低层 ID 是整数 `1/2`，会话和上层入口使用字符串 `P1/P2`。

直接 `Bridge.Play(request)` 不加入上层玩家跟踪和 Boss 受击联动，`StopPlayer` 也不追踪这种请求，需自行管理或扩展上层入口。
`Bridge.BossTarget` 兼容属性指向 P1，双人目标通过 `TryBuildRequest` 获取。
`SpellVfxHandle.IsValid` 仅表示非零，不代表效果仍存活；服务操作返回 false 可表示效果已结束。

`VfxImpact` 是效果时间轴通知（魔法弹/火球抵达、护盾展开、治疗开始），不是碰撞判定或伤害事件。
火焰只有首次命中通知，持续伤害计时需由玩法实现。护盾受击图案目前在屏幕随机分布，未按 `worldHitPosition` 精确定位。
正式护盾判定应先确认护盾有效，再调用句柄版受击 API，避免使用会自动补建护盾的调试便利方法。
配置和详细操作见 [COMBAT_VFX_INTEGRATION.md](COMBAT_VFX_INTEGRATION.md)。

## 6. 模式、场景与生命周期

`PveViewModeController`：`SetSinglePlayer(bool)`、`ToggleMode()`、`IsSinglePlayer`、`ModeChanged(bool)`。
控制器属于当前场景；会话 Mode 在更新中同步，不提供 setter。

- 模式 ID：`single / dual`；场景 ID：`GreatHall / ForbiddenForest / Chamber / BattleBridge`。
- Session、两份 Stats 和 HUD 跨场景保留；CombatVfx、Boss、相机、模式控制器和特效句柄属于当前场景。
- 切场景后重新从 Session 取 CombatVfx，不长期缓存旧引用/句柄；等待 `Loading == false` 且 `CombatVfx != null` 再施法。目前无专用 `BattleReady/SceneReady` 事件。
- 切模式停止在途特效与受击，单人禁用 P2 Boss/屏幕效果，不清空分数。
- 切场景重建 Boss、恢复场景默认形态、清除特效，保留会话和得分。
- 双人有两个独立 SpriteRenderer/动画器/形态/受击实例，共用帧资源。不要用 `FindFirstObjectByType<PveBossHitFeedback>()` 选择玩家。

关闭调试入口：`session.GetComponent<PveBattleNavigation>().SetDebugControlsEnabled(false)`；仅收起：`SetDebugPanelOpen(false)`。
这些方法不隐藏得分 HUD，也不关闭手机“释放→受击”的代码路径。

## 7. 已有网络消息

WebSocket 入口为网关 `/ws`；网关分配玩家编号，不采用手机自行声明的 playerId。

| 发送方 | 消息 | 关键字段/响应 |
| --- | --- | --- |
| 主机网页 | `create-room` | `mode` → `room-created`（roomId、mode、canLaunch、controllerUrl 等） |
| 手机 | `join-controller` | `roomId` → `controller-welcome`（roomId、playerId） |
| 手机 | `motion` | `seq, timestamp, alpha, beta, gamma, screenAngle, rotationRate, acceleration, accelerationIncludingGravity` |
| 手机 | `calibrate` | 网关补 roomId/playerId |
| 手机 | `cast` | `pressed: true/false`；Unity 当前仅处理按下，直接触发对应玩家普通受击 |
| 主机网页 | `start-battle` | `sceneId, songId`，模式取房间；默认大厅 |
| 主机网页 | `battle-command` | `action, value`，见下文 |
| 主机网页 | `stop-battle` | 结束本机所属会话 |
| 网关 → 主机 | `room-status / battle-status / battle-ended / battle-error` | 房间状态、战斗状态、退出或错误 |

`battle-command` 只支持 `scene`、`mode`、`attack(normal/fire)`、`form(normal/damaged)`、`quit`。
网页→网关→启动器命令链没有传 playerId，因此 attack/form 默认作用于 P1；Unity 收包代码虽有 playerId 处理，网页尚不支持分玩家命令。
四色魔法弹、治疗、护盾、计分目前仅有 Unity 调用/调试入口，没有对应 WebSocket 命令。

UDP 输入默认发往 `127.0.0.1:5005`；网关补 serverTimestamp，将手机 timestamp 转为 clientTimestamp。
进程控制由 BattleLauncher 管理凭据、递增指令 ID、重发、确认与心跳；玩法不应另建接收器抢占端口。
启动参数：`--rw-mode / --rw-scene / --rw-room / --rw-song / --rw-token / --rw-reply-port / --rw-udp-port`，由启动器填写。

Unity 约每 0.25 秒发送 battle-state，网关转为 battle-status，含模式、场景、加载状态、相机数、玩家数等。
`hitCount` 是两侧预览受击次数之和，`damaged` 目前只反映 P1；没有分玩家分数、Combo、生命值或特效列表。

## 8. 后续玩法接入待补项

1. Unity 新增玩法适配层，订阅输入，实现姿态映射、动作识别与音符判定。旧 Demo 的 CylinderMotionController 可参考，不同时启动其 UDP 接收器。
2. 如把“释放”作为正式输入，在 Session.Receive 的 cast 分支新增公开按下/松开事件，替换目前直接受击预览；当前没有该事件。
3. 确定统一音乐/谱面时钟：网页目前仅播放选曲试听音乐，确认曲目后在 1 秒内渐弱停止；仅启动时传 SongId，Unity 尚未接入战斗音乐播放，没有开始时刻、进度、暂停或跳转同步，不能直接做节奏判定。
4. 玩法计算总分/Combo 后写 Stats；自行管理生命值、伤害、治疗、护盾、胜负，再调用表现层。
5. 玩法定义完整开局、暂停、恢复、结算及按血量/时间转换形态规则，目前没有统一入口。
6. 若主体在外部进程，需要新增分玩家判定/特效/计分协议和状态回传，已有网络接口不足以远程驱动全部玩法。

本次仅整理文档，没有自动实现待补项。

## 9. 合入另一 Unity 主工程

建议优先把玩法加入当前 PVE 工程，复用网页启动链。如需搬入另一工程，迁移 `Assets/PVEEnvironment`、`Assets/GameplayVFX`、`Assets/TextMesh Pro` 及 `.meta`，保留相关背景、Boss 帧、材质、字体和配置；只复制 PVEEnvironment 已不足够。
对齐 Unity/URP/uGUI/Input System 依赖、渲染管线与四个构建场景；运行特效准备工具配置玩家 Layer 和 Shader 构建保留，检查字体资源。
合并 Session 自动启动、DontDestroyOnLoad、场景加载与输入职责，避免重复会话或 UDP 监听。
程序路径变化时同步网关 PVE_EXECUTABLE/构建脚本，不将整个旧工程 ProjectSettings 覆盖到主体工程。
