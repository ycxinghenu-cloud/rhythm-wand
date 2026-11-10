# 律动魔杖 · 手机网页控制版

`feature/shrinking-notes` 分支新增可设置时间与位置的缩圈 Note 练习：双击 **预览缩圈Note.cmd** 可先用鼠标测试，**启动缩圈Note试玩.cmd** 沿用手机扫码连接。具体谱面编辑、Unity 编辑窗口及程序接口见 [缩圈 Note 接口与试玩](docs/缩圈Note接口与试玩.md)。默认提供约 5 分 9 秒、336 个 Note 的《海德薇主题曲 · 星辉巡游》谱面，已接入本地音乐同步，尚未接入曲库选择和 Boss；原免安装发行包不会自动变成本分支版本。

电脑运行 Unity，手机扫码打开浏览器，授权传感器后控制魔杖。两名玩家均使用网页，不需要安装本项目手机 App 或手动信任证书。

## 直接试玩

完整的 Windows x64 试玩 ZIP 自带游戏、Python 及连接依赖，解压整个文件夹即可运行，不需要安装 Unity、Python 或 Node.js。源码仓库的首次构建要求仍见下文；不要把源码 ZIP 当成免安装试玩包。

1. 电脑和手机连接同一 Wi-Fi，或电脑连接手机热点；网络需要能访问互联网，并允许局域网设备互通。
2. 双击根目录 **启动网页试玩.cmd**，等待连接服务、Windows 游戏和电脑端魔法菜单打开，在菜单中点击 **双人模式**。
3. 配对页先选 **P1 · 左侧** 让第一台手机扫码，再选 **P2 · 右侧** 让第二台扫码。iPhone 使用 Safari，安卓优先使用 Chrome。
4. 点 **启用传感器并连接**，允许动作/方向权限；手机竖屏握稳后点 **重新校准**，保持页面在前台。
5. P1 控制左半屏，P2 控制右半屏；也可只连一台。电脑按 C 校准 P1，V 校准 P2。
6. 结束时关闭游戏，双击 **停止网页连接.cmd**。更换 Wi-Fi/热点后重新启动连接服务并扫新二维码。

电脑菜单：[http://127.0.0.1:8766/](http://127.0.0.1:8766/)。游戏内的 Open phone QR 按钮仍直接打开[配对页](http://127.0.0.1:8766/pair)，原版[简洁配对页](http://127.0.0.1:8766/pair/basic)保留在“连接遇到困难？”中。这些本机地址只供电脑打开，手机扫描页面生成的 HTTPS 二维码。

电脑端沿用魔法 UI 的菜单、背景、曲库试听和配对外观；手机扫码后的页面、授权按钮及旋转/虚拟平移控制保持原样。曲库目前支持试听与选择展示，尚未将所选歌曲或谱面传入 Unity；单人演练、设置入口仍为原 UI 的开发中状态。

## 试玩包检查更新

电脑魔法菜单右上角提供 **检查更新**，也可双击试玩包中的 `检查更新.cmd`。配置了项目组发布的更新源后，可检查版本、下载有变化的文件并确认安装；安装时退出本次游戏和连接服务，完成后自动重启，手机重新扫码。更新会校验发布签名与文件哈希，替换失败时恢复原版本，保留更新地址和非程序管理的用户文件。

当前只制作本地版本，`update-config.json` 的 `manifestUrl` 留空，按钮会显示“尚未配置在线更新地址”。本地升级验证不代表已发布网络更新；仅修改 GitHub 的 main 源码也不会自动更新已发出的试玩包。开发者打包和生成更新源见 [试玩包构建说明](tools/试玩包构建与更新.md)。

## 当前方案

- 手机：HTTPS 网页采集方向与不含重力的加速度。
- 连接：公网 HTTPS/WSS 用于页面与连接协商；动作数据走局域网 WebRTC DataChannel，再经本机 UDP 到 Unity。
- 控制：保留旋转、有限范围虚拟平移、自动回位、独立校准、返回前台恢复与双玩家。
- 电脑：原有分屏场景与魔杖，未改成 Unity WebGL。

网页平移是游戏中的动作映射，不能用于测量手机真实位移。需支持传感器权限与 WebRTC 的浏览器；微信等内置浏览器不作为验收环境。临时 HTTPS 入口依赖互联网和隧道服务，动作通道需要局域网互通。

## 源码与构建

Unity 版本：**6000.3.24f1**。在 Unity Hub 打开 `Unity_Project_MusicGame`，打开现有场景 `Assets/Scenes/MotionMappingDemo.unity` 并点击 Play；启动网页服务时使用：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\browser\start.ps1 -NoLaunch
```

关闭该 Unity 项目后，运行 `browser/build.ps1` 检查并打包。输出为 `Build/BrowserControl/RhythmWand.exe`。仓库已附带 Windows x64 版 cloudflared 及其许可证，无需另行下载；从源码启动仍需 Python 3.12 x64、Unity 6000.3.24f1 和 Windows Build Support，详见 [运行说明](browser/README.md)。试玩分发须复制整个构建文件夹和所需连接工具；Git 不提交缓存、Python 依赖与游戏构建产物。

核心脚本在 `Unity_Project_MusicGame/Assets/MusicGameMotionDemo`；`unity/Assets/MusicGameMotionDemo` 为同步的可导入副本。

## 说明与检查

- [运行环境、连接排查与平移算法](browser/README.md)
- [验证记录](browser/验证记录.md)
- [团队协作规范](CONTRIBUTING.md)

这是动作映射原型；音乐、谱面和完整游戏玩法由小组继续集成。
