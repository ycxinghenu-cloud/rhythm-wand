# PVE 环境与战斗表现维护说明

日常运行见 [工程 README](../../../README.md)，连接体感玩法见 [接口总表](../../../GAMEPLAY_INTEGRATION.md)，特效见 [接入说明](../../../COMBAT_VFX_INTEGRATION.md)。下文保留背景、氛围、Boss 素材的维护细节；日常直接打开现有场景，无须重新生成。


## 工作范围

本工程已包含四场景、单人／双人独立 Boss、正常／战损动画、受击反馈、得分/Combo HUD、手机数据接收，以及魔法弹、火焰、护盾、治疗表现。

尚未包含：魔杖模型与姿态/动作识别、音符/轨道和节奏判定、计分/Combo 规则、生命值/伤害/治疗/护盾结算、Boss AI、胜负与存档、统一音乐时钟、Live2D Cubism SDK。特效命中和 HUD 数值接口均已存在，但不执行正式玩法规则。

## 第一次创建场景

已有场景可由同级 `rhythm-wand-new-UI` 的网页主菜单启动为 Windows 独立战斗窗口。Unity 菜单 `PVE Environment → Common → Build Windows Battle` 生成 `Builds/Windows/PVEBattle.exe`；在网页工程 `gateway` 运行 `npm run dev` 后选择单人/双人即可进入。也可在关闭编辑器后从 `gateway` 执行 `npm run build:battle`。

Play / 独立运行时，左下角 `DEBUG +` 打开包含全部测试按钮的面板。`PveBattleSession` 保持房间、模式和双方分数，并在网关启动时接收手机数据；`PveBattleNavigation` 创建调试面板。切场景重建双方 Boss 及特效，分数/Combo 保留。网页启动默认进入大厅；关闭战斗窗口会通知网页恢复主菜单。编辑器中“返回主菜单”会退出 Play 模式。

Unity完成脚本编译后，在顶部菜单点击：

```text
PVE Environment → Great Hall → Create or Open Scene
```

工具会创建并保存：

```text
Assets/PVEEnvironment/Scenes/PVE_Environment_Prototype.unity
```

如果场景已经存在，该命令只会打开场景，不会覆盖已有内容。

## 场景接入约定

- Boss根节点：`PVE_Environment/GameplayAnchors/BossAnchor`
- 竞技场中心：`PVE_Environment/GameplayAnchors/ArenaCenter`
- 公共环境特效：`PVE_Environment/GameplayAnchors/SharedEnvironmentVFXAnchor`
- `PreviewOnly/BossSizePlaceholder`只表示Boss建议尺寸，不是正式Boss。
- `PreviewOnly` 中的相机支持单人全屏或双人左右分屏，使用 DEBUG 面板的模式按钮切换。
- 双人运行时在 BossAnchor 下新增 `BossVideoPreview_P2`；两侧访问应使用 `session.CombatVfx.GetBossHit/GetBossForm("P1"或"P2")`。
- `PVE_Environment/CombatVFX` 为运行时生成的特效适配器和玩家锚点。

## 单人 / 双人模式

独立战斗程序在没有 `--rw-mode` 参数时默认双人，网页启动时使用网页所选模式。Unity Editor 直接 Play 且没有显式传入该参数时，保留场景中 `PveViewModeController` 的初始单/双人设置；网页菜单选择不会传入手动启动的 Editor Play。运行时模式变化会同步更新场景相机、叠加魔杖视口与谱面玩家数。

| 场景 | Boss | 单人模式背景 |
| --- | --- | --- |
| Great Hall | Tom Riddle | `Background/SinglePlayer/GreatHall.png` |
| Forbidden Forest | Troll | `Background/SinglePlayer/ForbiddenForest.png` |
| Chamber | Snake | `Background/SinglePlayer/Chamber.png` |
| Battle Bridge | Dementor | `Background/SinglePlayer/BattleBridge.png` |

新背景来自工作区“补充全屏照片”，按原始比例铺满窗口，必要时裁去边缘，不拉伸。调整 Game 窗口宽高后会自动适配。
单人模式只开启 P1 相机，视口覆盖全屏，显示一个水平居中的 Boss；双人模式开启 P1/P2 两台相机，恢复原背景及左右半屏。两台相机分别显示 P1/P2 独立 Boss 实例，共用动画帧资源，依靠玩家 Layer 隔离。
切模式保留 Boss 大小和形态，但会停止全部在途特效与受击；P2 在单人下禁用，切回双人重新启用。密室的蛇在单人模式下比双人模式下移 0.25 个单位，切回双人恢复原站位；其他场景站位相同。大厅旧背景对应的烛火与窗户闪光只在双人模式启用，避免漂浮在新背景的错误位置；环境粒子和 Boss 受击火焰仍可播放。

运行时接口位于 `PreviewOnly` 的 `PveViewModeController`：`ToggleMode()`、`SetSinglePlayer(bool)`、`IsSinglePlayer`、`ModeChanged(bool)`。
重建控件：`PVE Environment → Common → Install or Refresh Single and Two Player Modes`。刷新 Boss 或独立场景时也会重新绑定模式控件。
当前运行时调试按钮统一使用英文和普通内置字体；旧序列化控件的 Canvas 已隐藏。现行集成验证使用 `PveBattleNavigationValidation.Run` 与 `PveCombatVfxValidation.Run`（不传 `-quit`，不截图）；旧单项验证仅作维护参考。

## 渲染排序约定

| 内容 | Order in Layer |
| --- | ---: |
| 天空 | -500 |
| 远景城堡 | -400 |
| 中景建筑 | -300 |
| 竞技场 | -200 |
| 后方环境雾/粒子 | -100 至 -1 |
| Boss及程序对象预留 | 0 至 99 |
| 前方环境粒子 | 100 至 199 |
| 前景遮挡 | 200 |

环境资源不要占用`0～99`，该范围留给后续Live2D Boss及相关程序对象。

## 背景替换方法

工程内置正式基础背景：

```text
Assets/PVEEnvironment/Background/SPR_PVE_GreatHall_Base.png
```

顶部菜单中的以下命令会自动配置并挂载这张图片：

```text
PVE Environment → Great Hall → Import and Assign Base Background
```

场景中的`BG_`对象已经包含`SpriteRenderer`和正确的排序值。手动替换方法如下：

1. 将PNG放入`Assets/PVEEnvironment/Background`；
2. 在图片Inspector中设置`Texture Type = Sprite (2D and UI)`；
3. 对`1182 × 1330`的`8:9`图片设置`Pixels Per Unit = 123.125`；
4. 设置`Mesh Type = Full Rect`、`Wrap Mode = Clamp`并关闭`Generate Mip Maps`；
5. 点击`Apply`；
6. 在Hierarchy选择`PVE_Environment/Background/BG_Arena`；
7. 将新图片拖到`Sprite Renderer → Sprite`槽位；
8. 将Transform重置为`Position (0,0,0)`、`Rotation (0,0,0)`、`Scale (1,1,1)`；
9. 保持`Order in Layer = -200`；
10. 在Game窗口以`16:9`检查左右两个`8:9`半屏。

如果新图片分辨率不同，可以先保持`Pixels Per Unit = 100`，然后只调整`BG_Arena`的`Scale X/Y`，直到刚好填满一个半屏。不要调整`BossAnchor`来迁就背景。

### 手动调整背景显示

- 背景太大：增大图片的`Pixels Per Unit`，或者减小`BG_Arena`的Scale。
- 背景太小：减小`Pixels Per Unit`，或者增大`BG_Arena`的Scale。
- 上下构图不合适：调整`BG_Arena Transform → Position Y`。
- 画面裁切过多：增大两台预览摄像机的`Orthographic Size`，但两台必须保持相同。
- 图片发糊：提高图片`Max Size`，并避免把低分辨率图片放大太多。
- 出现色块或像素感：将背景图片的`Compression`设为`None`、`Filter Mode`设为`Bilinear`，并保持`Generate Mip Maps`关闭。
- 检查实际画质时，将Game窗口左上角缩放设为`Fit`或`1x`；`2x/3x`只是放大预览，会直接显示源像素。
- 图片颜色异常：确认项目使用`Linear`色彩空间，并检查`GlobalVolume_PVE`中的Color Adjustments。

### 手动调整环境效果

- 环境尘埃：选择`EnvironmentVFX/VFX_AmbientDust`。
- 粒子太多：降低`Emission → Rate over Time`。
- 粒子太亮：降低`Main → Start Color`的Alpha。
- Bloom太强：选择`PostProcessing/GlobalVolume_PVE`，降低Bloom Intensity。
- 暗角太重：在同一Volume中降低Vignette Intensity。
- 整体太暗：在Color Adjustments中小幅提高Post Exposure。

## 高清动态氛围分层

场景已加入非像素风格的透明高清特效层：

```text
PVE_Environment/EnvironmentVFX/AnimatedAtmosphere
├─ Layer_WindowStars_Order_-150
│  └─ StarGlint_01 ... StarGlint_09
└─ Layer_CandleFlames_Order_-40
   └─ CandleFlame_01 ... CandleFlame_22
```

- 星光位于`-150`，只覆盖在背景窗户区域，仍处于Boss后方。
- 烛火位于`-40`，会轻微左右摆动、拉伸并随机改变亮度。
- 星光使用不同周期随机闪烁，不会同时亮起。
- 动画仅在运行时播放；点击Unity顶部的Play按钮即可查看。

特效原图位于：

```text
Assets/PVEEnvironment/VFX/GreatHall/Textures/SPR_VFX_CandleFlame.png
Assets/PVEEnvironment/VFX/GreatHall/Textures/SPR_VFX_StarGlint.png
```

### 手动修改烛火

1. 展开`Layer_CandleFlames_Order_-40`；
2. 选择任意`CandleFlame_XX`；
3. 移动`Transform Position`可以对准具体蜡烛；
4. 调整`Transform Scale`控制火苗大小；
5. 在`Pve Ambient Sprite Animator`中修改：
   - `Speed`：明暗变化速度；
   - `Minimum Alpha`：最暗亮度；
   - `Maximum Alpha`：最亮亮度；
   - `Sway Degrees`：左右摇曳幅度。

### 手动修改星光

1. 展开`Layer_WindowStars_Order_-150`；
2. 选择任意`StarGlint_XX`；
3. 移动Position，把星光限制在彩窗内部；
4. 调整Scale控制星芒大小；
5. 降低`Speed`会让闪烁间隔更长；提高`Maximum Alpha`会更明显。

可以取消勾选整个`Layer_WindowStars_Order_-150`或`Layer_CandleFlames_Order_-40`来单独关闭该效果。

如果层级被误删，使用菜单：

```text
PVE Environment → Great Hall → Create or Refresh Animated Atmosphere
```

该命令会重新生成全部烛火和星光，也会覆盖你对这些特效对象所做的手动位置调整。因此手调完成后不要再次点击刷新，除非确实需要恢复默认布局。

## Boss动态展示版

### 正常 / 战损形态切换

四个场景均可切换形态。进入 Play，打开 DEBUG 面板并选择 PLAYER 1 / PLAYER 2，再点击：

- `NORMAL`：正常形态。
- `DAMAGED`：战损形态。

两侧 Boss 形态独立，仅更新当前所选玩家。每次切换从对应动画第一帧重新播放，保持 15 FPS 循环；位置和缩放保持一致。

编辑模式也可以预览：选中 `PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview`，在 `Pve Boss Form Controller` Inspector 中点击“正常形态”或“战损形态”。编辑模式显示首帧，Play 模式播放动画。

| 场景 | 正常形态 | 战损形态 |
| --- | --- | --- |
| Great Hall | Tom Riddle | 战损汤姆·里德尔 |
| Forbidden Forest | Troll | 战损巨怪 |
| Chamber | Snake | 战损蛇 |
| Battle Bridge | Dementor | 暂时复用正常摄魂怪动画，界面标注 placeholder |

资源放在 `BossPreview/<角色名>/DamagedFrames/`，使用 `<角色名>_Damaged_000.png ... _150.png` 命名。源视频来自工作区 `战损视频` 目录；可用 `python Tools/extract_damaged_bosses.py` 重新处理。战损帧已按正常形态的可见高度和底部位置对齐，蛇的透明画布扩宽以容纳摆动尾部。

- `PveBossFormController.SetNormalForm()` / `SetDamagedForm()` / `ToggleForm()`：后续玩法代码可直接调用的接口。
- `PveBossFormController.IsDamaged`：当前形态；`UsesNormalForDamaged`：是否正在使用正常动画作为战损占位资源。
- `PreviewOnly/BossFormControls`：保留的旧控件 Canvas，运行时隐藏，实际使用常驻 DEBUG 面板。
- `PreviewOnly/Preview_EventSystem`：按钮输入事件系统。
- `PVE Environment → Common → Install or Refresh Boss Form Controls`：重新安装四个场景的形态资源和按钮，恢复为正常形态；已有 Boss 站位会保留。
- 现有单场景 Boss 刷新和全场景 Boss 刷新命令也会同步重建对应切换控件。

验证工具：`PveBossFormValidation.Run` 在 Play 模式逐场景检查按钮射线命中、点击响应、正常→战损→正常切换、首帧重置、持续播放、摄魂怪占位及站位保持。批处理运行该方法时不要传 `-quit`；验证完成会自动退出。

### Boss 受击预览

四个场景的 DEBUG 面板保留两种旧受击预览按钮，按所选玩家生效：

- **普通攻击**：显示约 0.18 秒红色蒙版并轻微颤动一次。
- **火焰连续攻击**：Boss 周围升起火焰，每隔 0.32 秒命中一次，共 6 次；火焰停止发射后自然消散。

当前按钮为 `ATTACK / FIRE HITS`。新火球效果使用 `FIRE`，自动复用连续闪红而不叠加旧火焰粒子。
正常和战损形态都支持受击，受击期间可以切换形态。重复点击火焰按钮会重启一轮攻击，不叠加计时器；普通攻击也可在燃烧期间触发。动画持续播放，效果结束或组件禁用时清除红色并恢复站位。

`BossVideoPreview` 上的 `PveBossHitFeedback` 提供两个公共接口：

```csharp
feedback.PlayNormalAttack(); // 单次受击
feedback.PlayFireAttack();   // 火焰连续受击
```

在该组件 Inspector 中可调整闪红时长、红色强度、颤动幅度、火焰命中次数与间隔。火焰对象位于 `BossVideoPreview/BossHitFlames`；蒙版使用 `PVE/Boss Hit` 材质，保留动画帧的透明轮廓，火焰使用 `PVE/Boss Flame` 粒子材质。

恢复全部场景配置：`PVE Environment → Common → Install or Refresh Boss Hit Effects`。原有 Boss 刷新命令也会自动配置受击效果及按钮。
运行验证：批处理调用 `PveBossHitValidation.Run`（不传 `-quit`），检查四个场景的按钮点击、单次闪红与颤动、六次火焰受击、粒子生命周期、攻击中切换形态、重复点击和禁用后的清理；不截图。
这些按钮用于受击视觉演示，目前不扣除生命值或自动切换战损形态。

### 密室专属蛇 Boss

密室（Chamber）已使用 `Boss Snake.mp4` 提取的独立蛇 Boss：

- 资源：`Assets/PVEEnvironment/BossPreview/Snake/Frames/Snake_000.png ... Snake_150.png`。
- 151 张 `540 × 960` 透明 PNG，15 FPS 循环，约 10.07 秒一轮。
- 蓝幕、独立生成标识和蓝色地面阴影已去除，边缘进行了蓝色溢出抑制。
- 场景节点仍为 `GameplayAnchors/BossAnchor/BossVideoPreview`，渲染顺序为 50。
- 默认 Local Position 为 `(0, 2.483283, 0)`，Local Scale 为 `(0.415512, 0.415512, 1)`。
- 按整段动画的有效透明轮廓校准：可见高度约 2.633 世界单位，占单侧画面高度约 24.38%，与密室原默认汤姆·里德尔（Tom Riddle） 一致；底部位置也与原默认站位对齐。
- 菜单 `PVE Environment → Chamber → Create or Refresh Snake Boss` 可单独恢复蛇 Boss。
- Common 中当前场景刷新和全场景刷新均按场景选择资源：密室使用蛇，禁林使用巨怪，决战石桥使用摄魂怪，其余场景使用汤姆·里德尔（Tom Riddle）。
- 密室 `Create or Refresh Scene` 会恢复上述默认站位；Boss 刷新命令保留已存在蛇 Boss 的手动站位。
- 视频的可复现处理脚本为项目根目录 `Tools/extract_snake_boss.py`，依赖 ffmpeg、numpy、Pillow 和 scipy。

### 禁林专属巨怪 Boss

- 源视频为工作区根目录的 `巨怪.mp4`。
- 资源：`Assets/PVEEnvironment/BossPreview/Troll/Frames/Troll_000.png ... Troll_150.png`。
- 151 张 `540 × 960` 透明 PNG，15 FPS 循环，约 10.07 秒一轮。
- 蓝幕、独立生成标识及地面阴影已移除；保留巨怪和木棒的原始动作。
- 默认 Local Position 为 `(0, 2.719899, 0)`，Local Scale 为 `(0.466003, 0.466003, 1)`。
- 可见高度约 2.814 世界单位，占单侧画面高度约 26.06%，与禁林原默认汤姆·里德尔（Tom Riddle） 一致；底部位置与原默认站位对齐。
- 菜单 `PVE Environment → Forbidden Forest → Create or Refresh Troll Boss` 可单独恢复巨怪。
- 禁林场景刷新命令恢复上述默认站位；巨怪刷新命令保留已有巨怪的手动站位。
- 重新处理视频：在项目根目录执行 `python Tools/extract_snake_boss.py --boss troll`；蛇使用 `--boss snake`。

### 决战石桥专属摄魂怪 Boss

- 源视频为工作区根目录的 `摄魂怪.mp4`。
- 资源：`Assets/PVEEnvironment/BossPreview/Dementor/Frames/Dementor_000.png ... Dementor_150.png`。
- 151 张 `540 × 720` 透明 PNG，保持源视频 3:4 比例，15 FPS 循环，约 10.07 秒一轮。
- 蓝幕、独立生成标识及蓝色地面阴影已移除；保留披风摆动、破布边缘及手部动作。
- 默认 Local Position 为 `(0, 2.339610, 0)`，Local Scale 为 `(0.514473, 0.514473, 1)`。
- 按全段动画有效透明轮廓校准，可见高度约 2.633 世界单位，占单侧画面高度约 24.38%，与石桥原默认汤姆·里德尔（Tom Riddle） 一致；下沿与原默认站位对齐。
- 菜单 `PVE Environment → Battle Bridge → Create or Refresh Dementor Boss` 可单独恢复摄魂怪。
- 石桥 `Create or Refresh Scene` 恢复上述默认站位；摄魂怪刷新命令保留已有摄魂怪的手动站位。
- 重新处理视频：在项目根目录执行 `python Tools/extract_snake_boss.py --boss dementor`。

以下汤姆·里德尔（Tom Riddle）帧动画说明适用于大厅。

为避免Windows视频解码的色彩警告和蓝幕抠像错误，Boss视频已转换为151张透明PNG帧：

```text
Assets/PVEEnvironment/BossPreview/TomRiddle/Frames/TomRiddle_000.png ... TomRiddle_150.png
```

“豆包AI生成”异常标识、蓝幕背景及地面阴影均已移除。人物与魔杖边缘经过柔化和蓝色溢出修正。TomRiddle 资源目录只保留最终透明动画帧，不包含中间视频或测试帧。

场景中的展示对象位于：

```text
PVE_Environment/GameplayAnchors/BossAnchor/BossVideoPreview
```

- 每帧尺寸为`360 × 640`透明PNG；
- 以`15 FPS`播放151帧，每轮约`10.07秒`；
- `Loop`已启用，最后一帧会自动回到第一帧；
- 使用SpriteRenderer，渲染顺序为`50`；
- 不再使用VideoPlayer、Windows Media Foundation或灰幕Shader；
- 原来的紫色`BossSizePlaceholder`已关闭；
- 点击Unity顶部Play按钮查看动画。

手动调整：

- Boss整体位置：调整`BossVideoPreview`的Local Position；
- Boss尺寸：调整`BossVideoPreview`的Scale；
- 每个场景都保存自己的Local Position与Scale，不再共用一套站位；
- 正交相机下修改Z不会让Boss看起来更远，应使用“缩小Scale并提高Position Y”的方式；
- 播放速度：修改`Pve Boss Frame Animator → Frames Per Second`；
- `15`为当前缓速；`12`更慢；`20`更快；
- 循环播放：保持`Pve Boss Frame Animator → Loop`勾选；
- 临时隐藏展示Boss：取消勾选`BossVideoPreview`；
- 恢复紫色尺寸占位：重新勾选`PreviewOnly/BossSizePlaceholder`。

如果演示节点被误删，可以使用：

```text
PVE Environment → Common → Refresh Boss Preview In All Scenes
```

该帧动画仅用于当前版本展示，不替代后续正式Live2D Boss接口。正式接入时删除或禁用`BossVideoPreview`即可，`BossAnchor`应继续保留。

## 第二场景：禁林

禁林场景与大厅场景使用相同的根节点、Boss接口、双人分屏相机及渲染排序：

```text
Assets/PVEEnvironment/Scenes/PVE_ForbiddenForest_Prototype.unity
```

正式背景资源位于：

```text
Assets/PVEEnvironment/Background/SPR_PVE_ForbiddenForest_Base.png
```

- `BossAnchor`、`ArenaCenter`、`P1ViewAnchor`、`P2ViewAnchor`和`SharedEnvironmentVFXAnchor`路径与大厅完全相同；
- Boss 使用独立巨怪的151帧透明动画、`15 FPS`和循环播放逻辑；
- 两台预览相机继续使用左右各半的`8:9`视口；
- 横向森林原图采用居中放大裁切，不进行横向拉伸；
- 背景构图和Boss展示站位均为禁林独立配置；
- 大厅专用的烛火和窗户星光已移除；
- Boss后方增加了低浓度、缓慢横向漂移的冷绿色林间薄雾（Order in Layer为`-100`）；
- 通用环境微粒已调整为更清晰可见的冷绿色林间微尘（Order in Layer为`-50`），仍位于Boss后方；
- 大厅和禁林场景均已加入Build Settings。

## 新增独立场景

以下两个场景使用相同的Boss接口、单人／双人相机切换、帧动画播放组件及渲染排序；密室使用独立蛇 Boss，石桥使用独立摄魂怪 Boss：

| 菜单分组 | 正式场景 | 正式背景 |
| --- | --- | --- |
| `Chamber` | `PVE_Chamber_Prototype.unity` | `SPR_PVE_Chamber_Base.png` |
| `Battle Bridge` | `PVE_BattleBridge_Prototype.unity` | `SPR_PVE_BattleBridge_Base.png` |

每个菜单分组均提供：

```text
Create or Refresh Scene
Validate Scene
Capture Preview
```

- `Chamber`使用独立的冷绿色微尘、顶部稀疏滴水及Volume Profile，不再使用绿色横向雾层；
- `Battle Bridge`使用独立的灰烬、浓硝烟、双层动态乌云及Volume Profile；
- 两张双人模式正式背景中的生成标识均已清理；
- 两个场景的双人模式均使用接近`8:9`的竖向背景，单人模式使用独立全屏背景。

### 场景隔离约定

- 大厅专用代码存放在`Editor/GreatHall`，只会打开和保存大厅场景；
- 禁林专用代码存放在`Editor/ForbiddenForest`，只会打开和保存禁林场景；
- 密室、决战石桥分别使用`Editor/Chamber`和`Editor/BattleBridge`；
- Boss展示等真正共用的编辑器代码存放在`Editor/Common`；
- 每个场景使用独立的微尘材质、雾气材质和Volume Profile，调整任意场景时不会改变其他场景；
- 四个场景共用Boss播放组件、接口路径、基础软粒子贴图和公共构建器；密室使用蛇帧资源，禁林使用巨怪帧资源，石桥使用摄魂怪帧资源，大厅使用 TomRiddle 帧资源。

### 环境特效资源分类

```text
Assets/PVEEnvironment/VFX
├─ Common
│  ├─ Materials/MAT_SoftParticle_Base.mat
│  └─ Textures/TEX_SoftDust.png
├─ GreatHall
│  ├─ Materials/MAT_AmbientDust_Soft.mat
│  ├─ Textures/SPR_VFX_CandleFlame.png
│  ├─ Textures/SPR_VFX_StarGlint.png
│  └─ Runtime/PveAmbientSpriteAnimator.cs
├─ ForbiddenForest/Materials
├─ Chamber/Materials
└─ BattleBridge/Materials
```

- `Common`只放所有场景确实共用的软粒子基础资源；
- 每个场景的微尘、雾、烟和光点材质只放在对应场景目录；
- 移动资源时必须连同`.meta`一起移动，以保持场景引用；
- 新增某个场景专属特效时，继续放入该场景目录，不要放回根`Materials`目录。

### 决战石桥动态战场氛围

```text
PVE_Environment/EnvironmentVFX
├─ VFX_BattleBridgeWarSmoke
│  ├─ Smoke_LeftGround
│  ├─ Smoke_CenterRuins
│  └─ Smoke_RightFire
└─ VFX_BattleBridgeStormClouds
   ├─ Cloud_BackLayer
   └─ Cloud_FrontLayer
```

- 三组硝烟分别从桥左地面、中部废墟和右侧火场缓慢升起；
- 乌云只覆盖画面上半部，远层与近层采用不同方向和速度形成视差；
- 乌云与硝烟都位于Boss后方，不占用Boss的`0～99`渲染区间；
- 在Unity顶部点击`Play`才能观察持续涌动；
- 单独恢复该效果：`PVE Environment → Battle Bridge → Create or Refresh War Smoke`。

### 密室顶部滴水

```text
PVE_Environment/EnvironmentVFX/VFX_ChamberCeilingDrips
├─ Drips_Back_Order_-35
└─ Drips_Front_Order_120
```

- 后层水滴位于Boss后方，前层仅保留极少量较亮水滴；
- 两层均从洞顶向下坠落，使用拉伸粒子形成细水线；
- 原`VFX_ChamberMist`绿色雾层及其材质已经删除；
- 单独恢复滴水：`PVE Environment → Chamber → Create or Refresh Ceiling Drips`；
- 在Unity顶部点击`Play`观察水滴连续下落。

### Boss展示站位隔离

| 场景 | Local Position | Local Scale |
| --- | --- | --- |
| Great Hall | `(0, 2.85, 0)` | `(0.68, 0.68, 1)` |
| Forbidden Forest（巨怪） | `(0, 2.719899, 0)` | `(0.466003, 0.466003, 1)` |
| Chamber（蛇） | `(0, 2.483283, 0)` | `(0.415512, 0.415512, 1)` |
| Battle Bridge（摄魂怪） | `(0, 2.339610, 0)` | `(0.514473, 0.514473, 1)` |

- 密室、石桥点击各自的`Create or Refresh Scene`时，只应用自己的站位；
- 禁林刷新命令只应用禁林站位；
- 大厅可使用`Great Hall → Apply Boss Preview Placement`恢复大厅默认站位；
- `Common → Refresh Boss Preview In All Scenes`只重建动画对象，并保留各场景已经保存的位置与缩放；
- 手动微调时请调整当前场景中的`BossAnchor/BossVideoPreview`，不要移动`BossAnchor`接口本身。

如需恢复或刷新禁林场景，在Unity顶部点击：

```text
PVE Environment → Forbidden Forest → Create or Refresh Scene
```

验证禁林场景接口：

```text
PVE Environment → Forbidden Forest → Validate Scene
```

## 验证

在顶部菜单点击：

```text
PVE Environment → Great Hall → Validate Scene
```

验证通过只代表场景骨架完整，最终仍需人工检查背景、构图、透明排序和环境特效。

## 单人 / 双人战斗 HUD 与测试面板

清晰度优化：得分、Combo 及其标题使用 TextMeshPro SDF 渲染，字体仍为 Cinzel Decorative Bold；移除旧文字阴影，单人标题使用 22 号字体，双人标题 20 号。SDF 字体资源在 `Resources/BattleFonts/CinzelDecorative-Bold-SDF.asset`，需要保留 `Assets/TextMesh Pro` 中的基础资源与着色器。

字体已改为随项目打包的英文字体：标题使用 **Cinzel Decorative Bold**，得分/Combo 数字使用同系列的 **Cinzel Decorative Bold**，调试控件使用内置普通字体。界面分别显示加粗的 `ROUND SCORE` 和 `COMBO` 标题，左下调试入口为 `DEBUG +`。字体资源及授权位于 `Resources/BattleFonts/`；以后换字体只需修改 `PveBattleUi.cs` 中的字体资源路径，并重新构建独立程序。

运行任意战斗场景时，`PveBattleSession` 自动创建常驻 UI。单人模式显示 P1 的得分和 Combo；双人模式分别在左半屏显示 PLAYER 1、右半屏显示 PLAYER 2 的独立得分和 Combo。双人布局按各自半屏锚定，采用更紧凑的尺寸。得分区采用 A 款星轨弧线半包围装饰；Combo 继续无边框显示。透明素材为 `Resources/BattleUI/ScoreCelestialArc.png`，不包含文字，标题与分数仍由 Unity 实时渲染。调试面板采用无装饰的灰色底板、普通按钮和输入框。数字增大时自动缩小字号，更新时轻微提亮。

左下角 `DEBUG +` 默认收起。双人模式下选择 `PLAYER 1` 或 `PLAYER 2`，输入框标题会标明当前玩家；`APPLY VALUES` 只更新所选玩家，`RESET SELECTED PLAYER` 只清空所选玩家，`RESET BOTH PLAYERS` 清空两人。单人模式自动选中 P1，并禁用 P2 编辑按钮。玩家选择同时作用于形态、攻击及新特效。面板还包含四场景、单双人切换、返回主界面，以及四色 BOLT、FIRE、SHIELD、HEAL、SHIELD HIT、STOP SELECTED、STOP ALL VFX。无效、负数及超出范围的输入不会覆盖已有值。旧测试 Canvas 运行时隐藏，避免按钮重复。

玩法接入接口（Unity 主线程调用）：

```csharp
var session = PveBattleSession.Instance;
var p1 = session.GetPlayerStats("P1");
var p2 = session.GetPlayerStats("P2");
p1.SetValues(123456L, 42); // 更新 P1 得分和 Combo
p2.SetValues(8750L, 17);   // 更新 P2，完全不影响 P1
p2.SetScore(9000L);       // 只更新 P2 当前总分（long）
p2.SetCombo(0);           // P2 断连由玩法显式更新，P1 连击不变
p2.ResetRound();          // 只清空 P2
session.ResetRound();     // 新的一局：清空 P1 和 P2
// 每位玩家的 Score / Combo 可读取；各自的 Changed(long, int) 可订阅。
// session.Stats 和 session.PlayerOneStats 均为 P1，兼容原单人调用。
// session.PlayerTwoStats 为 P2；GetPlayerStats 不接受 P1/P2 之外的 ID。
```

这些接口只记录、显示两名玩家的本局数值，不计算判定、奖励、连击或倍率；普通/火焰攻击演示也不计分。玩家 ID 与 `MotionInput.playerId` 的 P1/P2 一致，玩法根据输入所属玩家选择数据对象。API 将负值归零，无效玩家 ID 抛出 `ArgumentException`。两人数据及事件相互独立，随本次战斗窗口存续；预览切场景、单双人切换保留，单人模式隐藏的 P2 数据也保留，关闭窗口后不保存。后续真正开局时调用 `session.ResetRound()`。

所有测试按钮与玩家 HUD 独立，可整体关闭：

```csharp
PveBattleSession.Instance.GetComponent<PveBattleNavigation>()
    .SetDebugControlsEnabled(false);
```

样式与布局：`BossPreview/PveBattleHud.cs`（得分/Combo）、`PveBattleUi.cs`（字体/颜色/控件）、`PveBattleDividerGraphic.cs`（双人中线）；得分装饰使用 ScoreCelestialArc.png；调试面板为 `PveBattleNavigation.cs`。当前原型默认开放调试入口，正式玩法接入时可关闭。

功能验证：批处理执行 `PveEnvironment.Editor.PveBattleNavigationValidation.Run`，覆盖单/双人最大值字形、双人数据和事件隔离、玩家选择与输入边界、单独/整局清零、单双人显隐、4:3/16:9/21:9 半屏边界、四场景双人数据保留及返回。不依赖截图。

## 战斗特效与正式玩法接入

当前特效实现位于 `Assets/GameplayVFX`，配置位于其 `Resources/GameplayVFX/Configs`。来源项目 PVE_Scene_Magic 的改动不会自动同步。
治疗十字使用 HealCrossGraphic 的单个无重叠网格，中心与四臂透明度一致。
单侧效果通过 `session.CombatVfx.Play(spell, playerId, tier)` 调用，详情见 [特效说明](../../../COMBAT_VFX_INTEGRATION.md)。
输入、得分、模式、生命周期与网络边界统一见 [玩法接口总表](../../../GAMEPLAY_INTEGRATION.md)。

若合入另一 Unity 工程，需要 `Assets/PVEEnvironment`、`Assets/GameplayVFX`、`Assets/TextMesh Pro` 及全部必要资源和 `.meta`。
同时对齐包依赖、URP、四个构建场景、玩家 Layer 和 Shader 保留设置；合并 Session 启动和 UDP 输入职责。
不要复制 Library/Temp/Logs/UserSettings，也不要直接覆盖目标工程整套 Packages/ProjectSettings，具体依赖应逐项合并。
