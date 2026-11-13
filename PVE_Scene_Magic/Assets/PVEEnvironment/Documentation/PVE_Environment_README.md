# PVE环境原型使用说明

## 工作范围

本工程只负责PVE环境场景、构图和环境渲染，不包含以下内容：

- Boss模型、动画、程序和Boss战斗特效；
- 玩家、手部、魔杖与输入；
- 音符、轨道、判定及命中特效；
- 分数、连击、血条和正式UI；
- Live2D Cubism SDK及其运行时代码。

## 第一次创建场景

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
- `PreviewOnly`中的两台摄像机只用于检查左右分屏构图。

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

为避免Windows视频解码的色彩警告和蓝幕抠像错误，Boss视频已转换为151张透明PNG帧：

```text
Assets/PVEEnvironment/BossPreview/Frames/Boss_000.png ... Boss_150.png
```

“豆包AI生成”异常标识、蓝幕背景及地面阴影均已移除。人物与魔杖边缘经过柔化和蓝色溢出修正。项目只保留最终透明动画帧，不包含中间视频、测试帧或处理工具。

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
- 临时Boss继续使用同一套151帧透明动画、`15 FPS`和循环播放逻辑；
- 两台预览相机继续使用左右各半的`8:9`视口；
- 横向森林原图采用居中放大裁切，不进行横向拉伸；
- 背景构图和Boss展示站位均为禁林独立配置；
- 大厅专用的烛火和窗户星光已移除；
- Boss后方增加了低浓度、缓慢横向漂移的冷绿色林间薄雾（Order in Layer为`-100`）；
- 通用环境微粒已调整为更清晰可见的冷绿色林间微尘（Order in Layer为`-50`），仍位于Boss后方；
- 大厅和禁林场景均已加入Build Settings。

## 新增独立场景

以下三个场景使用相同的Boss接口、双人分屏相机、151帧Boss展示及渲染排序：

| 菜单分组 | 正式场景 | 正式背景 |
| --- | --- | --- |
| `Chamber` | `PVE_Chamber_Prototype.unity` | `SPR_PVE_Chamber_Base.png` |
| `Battle Bridge` | `PVE_BattleBridge_Prototype.unity` | `SPR_PVE_BattleBridge_Base.png` |
| `Ministry Atrium` | `PVE_MinistryAtrium_Prototype.unity` | `SPR_PVE_MinistryAtrium_Base.png` |

每个菜单分组均提供：

```text
Create or Refresh Scene
Validate Scene
Capture Preview
```

- `Chamber`使用独立的冷绿色微尘、顶部稀疏滴水及Volume Profile，不再使用绿色横向雾层；
- `Battle Bridge`使用独立的灰烬、浓硝烟、双层动态乌云及Volume Profile；
- `Ministry Atrium`使用独立的彩色魔法微粒、紫蓝薄雾及Volume Profile；
- 三张正式背景中的生成标识均已清理；
- 三个场景均使用接近`8:9`的竖向背景，不需要禁林那样的大幅横向裁切。

### 场景隔离约定

- 大厅专用代码存放在`Editor/GreatHall`，只会打开和保存大厅场景；
- 禁林专用代码存放在`Editor/ForbiddenForest`，只会打开和保存禁林场景；
- 密室、决战石桥和魔法部大厅分别使用`Editor/Chamber`、`Editor/BattleBridge`和`Editor/MinistryAtrium`；
- Boss展示等真正共用的编辑器代码存放在`Editor/Common`；
- 每个场景使用独立的微尘材质、雾气材质和Volume Profile，调整任意场景时不会改变其他场景；
- 五个场景只共用Boss帧、接口路径、基础软粒子贴图和公共构建器等明确的公共内容。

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
├─ BattleBridge/Materials
└─ MinistryAtrium/Materials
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
| Forbidden Forest | `(0, 2.65, 0)` | `(0.62, 0.62, 1)` |
| Chamber | `(0, 2.55, 0)` | `(0.58, 0.58, 1)` |
| Battle Bridge | `(0, 2.45, 0)` | `(0.58, 0.58, 1)` |
| Ministry Atrium | `(0, 1.90, 0)` | `(0.70, 0.70, 1)` |

- 密室、石桥、魔法部大厅点击各自的`Create or Refresh Scene`时，只应用自己的站位；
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

## 迁移到正式项目

正式分支确定后，关闭两个Unity工程，将整个目录连同`.meta`复制到正式工程：

```text
Assets/PVEEnvironment
```

不要复制`Library`、`Temp`、`Logs`、`Packages`、`ProjectSettings`或`UserSettings`。
