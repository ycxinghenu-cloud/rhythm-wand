# Motion Mapping Demo

这是手机姿态驱动虚拟魔杖的第一阶段 Demo。Android ARCore App 通过 UDP 将姿态发送到 Node 网关，再由 UDP `127.0.0.1:5005` 转发给 Unity；浏览器控制页仍可用于协议联调。

## 运行

### Android ARCore App 前置安装

使用 ARCore 手机 App 前，请先完成以下安装：

1. 前往 [Google ARCore Android SDK Releases](https://github.com/google-ar/arcore-android-sdk/releases)，下载并安装与手机兼容的 `com.google.ar.core`（Google Play Services for AR）APK。应用商店无法搜索时，可以直接安装该页面的发布 APK，并按系统提示允许安装未知应用。
2. 从本项目 GitHub **Releases** 页面安装手机端 APK。该 APK 会在后续上传，上传后请以 Release 中的 APK 文件为准；项目 APK 与 `com.google.ar.core` 需要分别安装。

完成后再启动手机端 App，并允许相机和网络权限。

1. 打开 `Unity_Project_MusicGame` Unity 项目。
2. 在菜单选择 `MusicGame > Motion Demo > Create or Open Demo Scene`，生成或打开 `Assets/Scenes/MotionMappingDemo.unity`。
3. 在项目根目录启动网关：

   ```powershell
   cd gateway
   npm.cmd run dev
   ```

4. 启动手机端 ARCore App，等待它自动发现网关并加入房间；必要时使用 App 的手动连接区域。
5. 保持手持魔杖面前竖直向上的姿势，在 App 中点击校准按钮。
6. 回到 Unity 点击 Play，观察左右半屏的 P1/P2 右臂和魔杖。

微信内置浏览器可能不提供 DeviceOrientation/DeviceMotion 权限；如果页面提示没有传感器权限，请选择“在浏览器中打开”，必要时使用网关的 HTTPS 启动脚本。

## 映射方式

每位玩家都有独立的第一人称相机和右臂：P1 在左半屏，P2 在右半屏。`VirtualArmController` 读取手机相对校准姿态，将手腕目标限制在视角前方的固定半径范围内，再用两段 IK 求解肩膀到肘部、肘部到手腕的骨骼位置。肩关节位于视角右下方，肘部向右侧弯曲；校准姿态下前臂和魔杖竖直向上。

魔杖是手部空物体的子物体，方向跟随肘部到手腕的前臂方向，因此手机转动时魔杖与手腕保持一致。角速度用于挥动速度、颜色和拖尾反馈。当前不使用线性加速度积分，也不模拟现实世界的精确 6DoF 位移；静止后保留当前姿态，需要回到起手姿态时重新校准。

方向箭头判定系统暂时关闭。若后续需要重新启用，可在 `MotionDemoBootstrap` 中将 `enableDirectionHud` 设置为 `true`，但应先完成新的判定方案验证。

## 调整参数

运行时玩家对象由 `MotionDemoBootstrap` 创建。手臂和魔杖参数位于 `VirtualArmController`：

| 参数 | 默认值 | 用途 |
| --- | ---: | --- |
| `shoulderOffset` | `(0.32, -1.0, 0.45)` | 右肩相对视角的位置 |
| `upperArmLength` | `0.78` | 上臂长度 |
| `forearmLength` | `1.05` | 前臂长度 |
| `wristReach` | `1.68` | 肩部到手腕目标的范围 |
| `wandLength` | `0.84` | 魔杖长度 |
| `positionSmoothing` | `14` | 手腕姿态平滑程度 |
| `rotationSmoothing` | `16` | 魔杖方向平滑程度 |

手机校准按钮会校准对应玩家；Unity 编辑器中按 `C` 校准 P1，按 `V` 校准 P2。网关和 Unity 的协议、玩家房间分配及 UDP 端口无需为本 Demo 另行修改。
