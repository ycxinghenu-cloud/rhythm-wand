# 缩圈 Note 模块

职责分离：`NoteChart` 定义可编辑谱面，`NoteTimeline` 负责纯时间/位置判定，`MusicNoteClock` 同步音乐和谱面时钟，`ShrinkingNoteGame` 接入现有手机输入并管理练习状态，`MagicNoteGraphic` 仅负责绘制。

对外入口为 `ShrinkingNoteGame.LoadChart`、两个 `ScheduleNote` 重载与 `NoteJudged` 事件。出现时间使用秒，坐标使用单名玩家视口中的 0～1，y 从下向上。默认目标半径为视口短边的 0.052，缩圈时长 1.2 秒，外圈起始半径为内圈的 1.55 倍。

默认谱面使用项目已有《Hedwig's Theme》音频，长约 5 分 9 秒，共 336 个普通 Note，覆盖上、中、下、左右区域的 45 个位置，按连续路径依次判定。谱面最外层 `musicResource` 指定 `Resources` 下的音频路径，不含扩展名；本首为 `NoteMusic/hedwig-theme`。音乐和 Note 共用时钟，暂停、断线恢复、重新开始同步处理。时间点由实际起音提取后编排，仍可按试玩结果精修。

不再提供单人／双人切换按钮；P2 在本轮开始前已连接时自动共同开始，开局后参与者固定。手机网络和旋转、虚拟平移算法保持不变。

完整操作及接口说明见仓库根目录 `docs/缩圈Note接口与试玩.md`。示例配置在 `Assets/StreamingAssets/Notes/practice-notes.json`。

验证菜单：`Tools/Rhythm Wand/Verify Shrinking Notes`；构建 `browser/build.ps1` 也会执行检查。
