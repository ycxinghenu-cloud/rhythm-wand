# Motion Mapping Demo

> 这是旧体感柱体 Demo，保留姿态、加速度位移映射和校准参考。当前战斗开发与网页启动目标为同级 `PVE_Scene_Prototype`，接口见该工程 `GAMEPLAY_INTEGRATION.md`。本 Demo 不会自动把映射结果传给当前战斗工程；不要与独立战斗程序同时监听默认 UDP 5005 端口。以下为旧 Demo 的使用说明。

在一个空 3D 场景内新建空物体 `MotionDemo`，添加 `MotionDemoBootstrap` 组件，然后运行 Play Mode。

也可以从菜单 `MusicGame > Motion Demo > Create or Open Demo Scene` 自动创建 `Assets/Scenes/MotionMappingDemo.unity`。

该组件会在运行时创建左右双人第一人称视角：P1 左半屏，P2 右半屏。每个视角有自己的相机、柱体、球面辅助线、拖尾和调试 HUD；相机和柱体按玩家隔离，不会看到另一位玩家的柱体。网关必须运行在同一台电脑上，并向 `127.0.0.1:5005` 转发 UDP 数据。

手机页面的校准按钮分别校准 P1/P2；Unity Editor 中按 `C` 可校准 P1，按 `V` 可校准 P2。

当前坐标映射已针对本 Demo 反转 W3C `beta` 前后倾斜符号，使手机向前/向后倾斜与柱体方向一致；如果更换手机姿态安装方式，只需调整 `CylinderMotionController.DeviceOrientationToQuaternion`。

Android 真机要求手机和电脑在同一个 Wi-Fi。启动 `gateway` 后，从电脑页面扫码；Unity 只接收本机 `127.0.0.1:5005` 的 UDP，不需要在手机上填写 Unity 地址。

柱体朝向来自手机姿态；柱体原点来自手机的去重力线性加速度。每个相机位置就是半球球心，柱体中心初始位于视野下方偏前，平移后投影到半径固定的前方球面；靠近相机平面的边缘受限，避免柱体运动到眼后。不是把半球球心移到柱体旁，也不是现实空间的精确 6DoF 定位：径向动作会投影为球面运动，不会独立重现前后距离。

平移响应已增强，停止挥动后缓慢回到下方初始位置，校准会同时清零位移、速度和旋转。球面范围大于相机可见区域，大幅动作可能使柱体短暂超出屏幕边缘；可通过增大 `Field Of View` 改善可见范围。

## 体验与调参

1. 若处于 Play Mode，先停止，等待 Unity 编译完成，再重新点击 Play；原来的 `MotionMappingDemo` 场景即可，不必重新导入或重建。
2. 沿用现有网关连接。在手机保持舒适的准备姿势时点击校准。
3. 保持手机倾角尽量不变，左右/上下移动，确认 HUD 的 `displacement` 与柱体中心位置变化；再原地倾斜，确认旋转仍有效。静止后会保留当前位置，不再自动回中；需要回到起始位置时重新校准。
4. 两台手机同时接入同一房间可分别测试 P1/P2；一台手机也能先验证 P1。

在 Play 前选择场景中的 `MotionDemo`，在 `MotionDemoBootstrap` Inspector 调整以下参数。这里的设置会传入运行时生成的两根柱体，优先在这里调参，而不是只改脚本的默认值。

| 参数 | 默认值 | 用途 |
| --- | --- | --- |
| Position Hemisphere Radius | 4.35 | 视角到柱体中心的球面半径（Unity 单位，不代表真实米数） |
| Field Of View | 75 | 单个视角的垂直视野；建议 Game 窗口使用 16:9 |
| Cylinder Half Length | 0.42 | 柱体总长度的一半，使整根魔杖位于屏幕下方 |
| Acceleration Sensitivity | 5 | 越大，同样手机动作的屏幕位移越明显 |
| Velocity Damping | 2.8 | 越小，移动惯性越强；本版本不再自动回中 |

手机必须提供线性加速度；若 HUD 显示 `unavailable - orientation only`，只能旋转，先检查手机页面传感器数据。手机和网关协议没有变化，不需要重启网关或重新生成二维码来获得新视角。

## 自动检查

关闭 Unity 编辑器后，可使用安装的 Unity 执行静态/无画面回归检查（不保存场景）：

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.3.24f1\Editor\Unity.exe' -batchmode -nographics -projectPath 'D:\Working\works\Homework\MusicGame\Unity_Project_MusicGame' -executeMethod MusicGame.MotionDemo.Editor.MotionDemoFirstPersonChecks.Run -logFile 'D:\Working\works\Homework\MusicGame\first-person-check.log'
```

成功日志包含 `FIRST_PERSON_CHECKS_PASS`。检查覆盖左右视口、玩家/辅助线隔离、视角内球面边界、平移范围、无自动回中和校准；画面效果与真机手感仍需 Play Mode 验证。
