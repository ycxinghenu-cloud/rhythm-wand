# 缩圈 Note：时间、位置接口与试玩

源码分支：`feature/shrinking-notes`。主项目为 `Unity_Project_MusicGame`，场景为 `Assets/Scenes/MotionMappingDemo.unity`。这一版在现有动作控制上增加 Note 练习，不改变手机页面、网络协议、魔杖旋转和虚拟平移算法。

## 1. 怎样自己设置 Note

编辑 `Unity_Project_MusicGame/Assets/StreamingAssets/Notes/practice-notes.json` 的 `notes` 数组。一个 Note 的写法：

```json
{
  "id": "my-note-01",
  "appearTime": 2.0,
  "hitTime": 3.2,
  "x": 0.3,
  "y": 0.65,
  "radius": 0.052,
  "kind": 0
}
```

含义：本轮开始 **2 秒**时在画面偏左上方出现，外圈用 **1.2 秒**缩小，在 **3.2 秒**与内圈重合并判定。

| 字段 | 设置内容 |
| --- | --- |
| `id` | Note 的唯一编号，不可重复 |
| `appearTime` | 出现时间，单位秒；从开局倒计时结束后开始计时 |
| `hitTime` | 外圈与内圈重合的时间；两者之差就是缩圈时长 |
| `x` | 单名玩家画面内的横坐标，0 最左、0.5 中间、1 最右 |
| `y` | 单名玩家画面内的纵坐标，0 最下、0.5 中间、1 最上 |
| `radius` | 内圈半径占该玩家画面短边的比例，默认 0.052 |
| `kind` | 0 为普通 Note；1 为预留的按键型特殊 Note，目前可在鼠标测试中验证 |

不用填整块电脑屏幕的像素坐标。双人使用相同谱面时，位置会分别映射到 P1、P2 各自的画面中，判定相互独立。建议先把目标放在画面中部，避免外圈被画面边缘裁切，或落在顶部、底部操作栏后面。

默认谱面为 **《海德薇主题曲 · 星辉巡游》**，使用项目原有的《Hedwig's Theme》音频，完整播放约 **5 分 9 秒**。共 **336 个普通 Note**，每个缩圈 **1.2 秒**，相邻判定时间约相隔 **0.56～1.90 秒**。同屏可提前看到后续光圈，按编号依次接圈，不要求一根魔杖同时碰到两个不同位置。

位置覆盖上、中、下、左右及四个斜向区域，共 45 个不同坐标，横向范围为玩家视口的 18%～82%，纵向范围为 25.5%～74.1%。每段按斜线、折返、小弧线等连续路径编排，并小幅改变位置，不再只在上方一条圆弧出现。已检查画面边界和现有长度魔杖的几何可达性；几何上能到达不代表握持一定舒适，具体手机手感还需要试玩确认。

时间点依据这份实际音频的明显起音提取，并过滤过密事件，再配合有规律的路径形成第一版谱面。它不是随机生成，也尚未经过逐音人工精修；可以继续用编辑窗口调整时间和位置。歌曲尾声保留自然收束，最后一个 Note 在约 4 分 58 秒判定，音乐播放完后结束本轮。

外圈起始半径改为内圈的 **1.55 倍**（原为 2.5 倍），命中光效保留 0.35 秒，减少回到同一位置时的遮挡。想调整缩圈时长，修改 `hitTime - appearTime`；想调整节奏，修改相邻 Note 的时间差；想调整外圈从多远处开始，修改 `style.approachScale`。文件顺序不决定节拍顺序。

本次默认半径从 0.065 调小至 **0.052**，内圈和外圈再等比缩小 **20%**，缩圈时长不变。可见内圈就是判定范围，修改半径时两者同步变化。

## 2. 不手写坐标的编辑窗口

1. 用 Unity 6000.3.24f1 打开 `Unity_Project_MusicGame`。
2. 菜单选择 **Tools → Rhythm Wand → Note Layout Editor**。
3. 选择一个 Note，填写出现时间与命中时间，点击预览区域放置它，也可以拖动 x、y 滑块。
4. 点击“保存谱面”。这会写入上述 JSON 文件。
5. 在 Editor Play 中按 **R** 重新载入；如果运行的是已构建的 exe，重新双击下面的预览启动文件，再在游戏按 R，先把源谱面同步到构建目录。

窗口也可以新增 Note、调整半径、光圈颜色、“外圈起始倍数”、曲名和本地音乐资源路径。新增 Note 默认比最晚一个 Note 晚 0.6 秒判定，并提前 1.2 秒出现；实际节奏按歌曲修改。这里只编辑谱面数据，没有修改手机控制的灵敏度或校准参数。

谱面最外层的 `musicResource` 为 Unity `Resources` 下音频资源的相对路径，不含扩展名。本首填写 `NoteMusic/hedwig-theme`，对应 `Assets/Resources/NoteMusic/hedwig-theme.mp3`。更换音频资源后需重新构建；只改已经打包的资源名称、Note 时间或位置可重新载入 JSON。留空时可运行无音乐的基础练习；代码也可通过 `LoadChart` 显式传入自有音乐时钟。

## 3. 如何本地试玩

**先用鼠标检查谱面：**

1. 双击根目录 `预览缩圈Note.cmd`。
2. 点击底部“鼠标测试”，再点击“开始练习”；也支持 **F2**、**Enter** 快捷键。
3. 把鼠标移入金色内圈并保持，外圈缩到内圈时判定。普通 Note 不用点击。
4. **Space** 暂停，**Enter** 继续；**R** 重新载入；**F3** 查看原有调试信息。

鼠标测试只用于快速检查位置和判定，不会让鼠标修改魔杖的旋转、平移。已移除“单人练习／双人练习”切换按钮：只有 P1 时由 P1 开始，P2 在开始前也已连接时，两人共同开始。开局后参与者固定，避免 P2 断线被误当作退回单人而继续游戏。鼠标测试只测试 P1，双人实际体验需要两台手机。

**用手机控制：**

1. 先退出其他目录的游戏和连接服务，避免复用 UDP 5005、TCP 8766 端口。
2. 电脑和手机保持局域网互通，双击 `启动缩圈Note试玩.cmd`。
3. 在原有电脑网页中配对，也可打开 `http://127.0.0.1:8766/pair`，用手机扫描对应 P1/P2 的 HTTPS 二维码。
4. 手机上点击“启用传感器并连接”，授权并校准；回到游戏点击“开始练习”。如果刚用过鼠标，先按 F2 切回手机控制。

两种启动入口都会把源 JSON 同步到构建目录。只改谱面无需重新构建 C#；修改代码后，在关闭这个项目的 Unity Editor 和游戏后运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\preview-notes.ps1 -Rebuild
```

首次从源码构建需要本机 Unity；手机试玩沿用项目现有 Python 服务与隧道要求。这个分支提供源码，没有重新制作对应的免安装发行包；下载分支源码与下载 Release 试玩包是两种不同的运行方式。

窗口默认使用 1600×900，小屏幕会按可用分辨率适当缩小，也可以拖动调整或最大化；主要文字和按钮字号已增大。魔杖长度由 1.2 调至 0.96 个场景单位，改为细长的深棕木质杖身、雕刻握柄和渐细杖尖，移除了白色圆柱、球形握点及尖端方向杆。模型底端仍是原握持支点，判定点对应新模型的真实杖尖，旋转与虚拟位移算法不变。

## 4. 给队友调用的程序接口

命名空间：`MusicGame.MotionDemo.Notes`。`game` 是场景中已经配置好的 `ShrinkingNoteGame` 组件引用。

```csharp
// 在本轮第 40 秒，于左上方出现一个 Note，1.2 秒后重合。
// 要在第 40 秒之前调用；id 不得与谱面中已有 Note 重复。
game.ScheduleNote("extra-01", 40f, new Vector2(0.3f, 0.65f),
                  approachSeconds: 1.2f, radius: 0.052f);

// 已有谱面明确给出两项时间时，也可以直接传完整定义。
game.ScheduleNote(new NoteDefinition {
    id = "extra-02", appearTime = 45f, hitTime = 46.2f,
    x = 0.7f, y = 0.55f, radius = 0.052f,
    kind = NoteKind.Normal
});
```

| 接口 | 用途 |
| --- | --- |
| `LoadChart(NoteChart chart, INoteClock musicClock = null)` | 加载谱面并清零；默认加载 `musicResource` 对应音乐，也可传入自有音乐时钟 |
| `ScheduleNote(id, appearTime, position, approachSeconds, radius, kind)` | 按出现时间、位置与缩圈时长添加一个未来 Note |
| `ScheduleNote(NoteDefinition note)` | 按完整定义添加一个未来 Note |
| `SetPaused(bool paused)` | 暂停或请求恢复本轮，同步冻结音乐、光圈和判定时钟 |
| `NoteJudged` 事件 | 每名玩家、每个 Note 只发出一次结果，供计分、Boss 与特效模块订阅 |

动态添加的 Note 也进入当前轮的谱面快照，重新开始这一轮时保留；从 JSON 重新载入会以文件为准。本地音乐谱面要求 Note 判定与反馈在音乐结束前完成，越界时会提示错误。不要用 `Update` 每帧重复调用 `ScheduleNote`。重叠的特殊 Note 不应要求同一玩家用一次按键同时完成。

```csharp
void OnEnable()  { game.NoteJudged += HandleNote; }
void OnDisable() { game.NoteJudged -= HandleNote; }
void HandleNote(NoteJudgement result) {
    // result.PlayerId：P1 / P2
    // result.NoteId、Kind、Grade、TargetTime、JudgedAt
    // 队友在此把结果交给判定计分 / Boss 模块，不要再次判这个 Note。
}
```

## 5. 当前边界与后续接入

- 普通 Note 按需求书 FR-05，在目标时刻检查杖尖位置；提前进入并保持可以命中。不是出现时点击，也不需要额外做出一次挥击。
- 特殊 Note 的判定接口已预留：在目标区域内、判定时间窗口内收到一次新的释放事件才判成功，鼠标测试中可用左键验证。当前主分支手机页没有接通释放按钮事件，因此手机试玩先用 `kind: 0`，不能把该接口视为已经完成的手机施法功能。示例谱面全部使用普通 Note。
- 断线冻结整轮；恢复动作连接后，完成校准并在电脑确认，3 秒倒计时后继续。恢复等待超过 60 秒结束本轮。它不会把通信自动重连当成游戏立即恢复。
- 已接入这首本地音乐，音乐与两名玩家的谱面共用 `MusicNoteClock`：以同一 DSP 时刻启动，暂停、断线时一起停止，恢复时从原位置继续，重新开始则回到开头。尚未接入曲库选择、团队倍率和 Boss 伤害。命中统计、个人连击与判定事件已经提供。
- 其他音乐模块可实现 `INoteClock`：`SongTime` 返回当前歌曲播放时间，`Reset()` 重置歌曲及时间，`SetPaused()` 同时暂停/恢复歌曲。两名玩家必须共用这个电脑端时钟。
- 视觉使用程序绘制的金色符文内圈、紫色缩圈与蓝色命中光效。更换 `MagicNoteGraphic` 或配置颜色不应修改 `NoteTimeline` 的判定逻辑。

## 6. 源码位置

- 数据定义：`Assets/MusicGameMotionDemo/Scripts/Notes/NoteChart.cs`
- 时间与判定：`Assets/MusicGameMotionDemo/Scripts/Notes/NoteTimeline.cs`
- 音乐与同步计时：`Assets/MusicGameMotionDemo/Scripts/Notes/MusicNoteClock.cs`
- 生成接口与试玩流程：`Assets/MusicGameMotionDemo/Scripts/Notes/ShrinkingNoteGame.cs`
- 光圈绘制：`Assets/MusicGameMotionDemo/Scripts/Notes/MagicNoteGraphic.cs`
- 木质魔杖：`Assets/MusicGameMotionDemo/Scripts/CarvedWandVisual.cs`，木纹着色器在 `Assets/MusicGameMotionDemo/Resources/RhythmWandCarvedWood.shader`
- 编辑器：`Assets/MusicGameMotionDemo/Editor/NoteLayoutEditor.cs`
- 自动检查：`Assets/MusicGameMotionDemo/Editor/ShrinkingNoteChecks.cs`

以上 `Assets` 路径均位于 `Unity_Project_MusicGame`。`unity/Assets` 中同时保留了对应的可导入脚本与示例 JSON 镜像；实际修改与构建优先使用完整工程。
