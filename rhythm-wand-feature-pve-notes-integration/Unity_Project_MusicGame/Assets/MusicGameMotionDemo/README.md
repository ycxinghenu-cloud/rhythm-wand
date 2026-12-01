# Motion Mapping Demo：手机网页控制

使用 Unity 6000.3.24f1 打开主工程与现有 MotionMappingDemo 场景。手机扫码、启用传感器并校准；P1/P2 分别控制左右分屏。启动方式见根 README 和 browser/README.md。

## 脚本职责

- `UdpReceiver`：只接受本机浏览器桥接的 browser-motion 数据；校验数据、房间、序号和校准号，分别维护 P1/P2，并向桥接返回真实接收确认。
- `BrowserPoseMapper`：方向映射为相对旋转；线性加速度经过死区、低通、偏差估计与阻尼弹簧，产生有界的游戏偏移。
- `BrowserWandController`：直接使用映射器的旋转和偏移驱动魔杖，处理平滑、轨迹、手动校准和断线显示。
- `MotionDemoBootstrap`：生成两台相机、分屏、魔杖和参考范围；提供 C/V 校准和打开二维码页按钮。
- `BrowserControlChecks`：检查旋转、平移、静止、限位、校准、重连、旧协议拒绝及双玩家互不干扰，并构建 Windows 程序。

## 保留的控制和布局

魔杖长度 1.2，初始握点 `(0,-0.42,1.55)`；位置/旋转平滑参数及相机视角沿用网页版本。网页平移范围 x/y 为 0.65、z 为 0.45 个场景单位，停止动作后自动回位。方向 HUD 默认关闭，与此前试玩画面一致。

VirtualArmController、CylinderMotionController 和方向判定脚本属于较早的电脑端算法实验，保留供后续玩法开发参考；当前场景统一由 BrowserWandController 接收网页动作。它们不是手机 App 工程，也不会开启另一条手机输入通道。

网页不调用手机摄像头，不提供视觉定位或真实距离测量。
