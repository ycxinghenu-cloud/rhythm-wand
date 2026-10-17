# 手机体感魔杖原型：使用指南

## 当前玩法：击球与迎面圆环交替

- **木质魔杖外观**：细长渐细的木质杖身、雕刻握柄和环状木雕细节。模型总长保持3.29个Unity单位，原3.2单位击打判定范围不变；握柄位置、旋转和平移控制不变。
- **击球与画圈使用同一套控制**：全程使用普通模式的三维旋转跟随和左右、上下、前后小范围平移，平移停下后自动回位。圆环出现或结束只改变任务，不切换控制方式、不重新校准魔杖。
- **手柄位于画面中下部**：场地与圆环保持在游戏区中央，只把魔杖的静止握柄位置下移。光球围绕手柄上方的扁椭圆分布，下方目标抬高并内收，上方目标也在杖长内；无需靠额外平移才能够到。普通光球不再要求朝手柄下方翻转，旋转与平移的对应关系不变。大圆环以场地中心完整显示，不要求魔杖沿圆环边缘移动；窗口变化时自动调整取景。
- **光球恢复透视效果**：从远处飞近，随距离接近而变大。判定半径和有效挥击时间稍微放宽，下方光球更靠近柄部、命中容差更大；仍需要近期的真实动作，放着不动不会自动得分。
- **大圆环自动穿插**：先玩约14秒光球，停止出新球并等待已有光球结束，然后出现一个橙色大圆环。半径3.2个Unity单位，与魔杖最长判定线相同；圆环从深度约23.58飞到0.25，速度约5.83个Unity单位/秒，是原来的2倍。起点移得更远，飞近时间由3秒延长为4秒，给玩家更长的准备时间。
- **看到圆环就可以开始画圈**：从圆环出现起有5秒。用平时的旋转操作，让魔杖从柄到尖的方向在画面中扫过约180°（半圈），顺逆时针均可，通过加500分；不要求精确碰到圆环，也不必等圆环飞近。画圈判定只观察实际魔杖朝向，不放大小幅倾斜，不改变魔杖动作。
- 中途稍停、回中、轻微反向不会扣掉已经走过的有效圆弧。重复摇晃同一小段不反复累计，明显跳变也不计入。进度到100%表示达到180°，并非要求整圈。
- **通过或超时都立即继续出球**：圆环判定进行期间没有光球；一达到180°，圆环立即变为光球同款的蓝色，保留约0.65秒后消失，同时生成下一颗从远处飞来的光球，不等满5秒，也不等圆环飞到近处。超过5秒未完成则圆环消失、不扣已有分数，同样立即出球，没有3秒休息。蓝色仅是成功提示，不会切换控制方式或阻塞出球。底部 “圆环挑战” 可提前安排下一次圆环；会先等已有光球结束。
- 断线或暂停会冻结游戏时间，恢复时不把中断期间的姿态跳变算作圆弧。未完成的圆环重新校准会清除其画圈进度；每个圆环只加分一次。旋转和平移控制全程一致。
- 窗口默认1600×1000，字体和按钮放大，侧栏可滚动。“切换为全屏 / 切换为窗口” 切换全屏。网络连接步骤与原来相同。

画圈按魔杖朝向在画面中的有效圆弧判定，不测量手机在现实空间中的圆形位移。单纯平移、绕杖身自身长轴转动或反复摇晃同一小段，不会累计成一圈；杖尖几乎正对屏幕时暂不计入方向，避免投影过短产生角度跳变。实际手机手感与连接状况仍需真机试玩确认。

手机旋转控制魔杖朝向，挥动或短促平移带动魔杖柄移动，停下后自动回位；玩家在光球到达时挥动魔杖击球。

**工程版本：Unity 6000.3.24f1（6.3 LTS）。** 在rhythm-wand小组仓库中建议放在`prototypes/phone-wand-demo/`，作为独立技术原型。正式游戏仍从`Unity_Project_MusicGame/`打开；本原型有自己的Python连接服务，暂未整合到正式工程的Node.js网关。

- 上传步骤：[GitHub上传指南](GITHUB_UPLOAD.md)。
- 验证状态：[验证记录](VALIDATION.md)。

## 一、当前功能

| 项目 | 当前行为 |
|---|---|
| 手机朝向 | 浏览器方向传感器驱动魔杖，可以重新校准 |
| 魔杖移动 | 去重力加速度与旋转挥舞产生有限虚拟位移，带死区、边界、阻尼和自动回位 |
| 光球范围 | 手柄上方的扁椭圆一周；下方目标更靠近手柄，左右对称，所有目标在杖长以内；第一颗在正上方 |
| 出球间隔 | 光球阶段每次随机1.75～2.5秒；圆环判定进行中停止出球；通过或超时均立即恢复；暂停或断线时计时冻结 |
| 飞行速度 | 每颗随机2.4～2.8个Unity单位/秒，本次保持不变 |
| 计分 | 有近期输入动作且魔杖接触光球时+100；漏球不扣分；支持暂停和重置 |
| 大圆环 | 与光球交替；速度翻倍、从更远处飞近耗时4秒；出现起5秒内实际魔杖扫过180°即可+500并立即继续，不要求精确接触 |
| 连接 | 网页与初次协商经公网HTTPS/WSS；动作只走局域网WebRTC，不回退公网动作传输 |
| 当前范围 | 一次一部手机；无音乐节奏判分、双人分屏或房间系统；不追踪现实移动距离 |

缓慢匀速平移可能没有明显响应。这里提供的是游戏手感，不是精确空间定位。手机没有有效去重力加速度时，可以继续旋转控制，但纯平移不会生效。

## 二、第一次使用：安装环境

本指南面向**Windows 10/11 x64电脑 + iPhone Safari**。Android浏览器的传感器和权限兼容性，需要另外实机验证。

1. 安装Unity Hub，通过Hub安装**6000.3.24f1**，完成Unity许可证激活。版本以`ProjectSettings/ProjectVersion.txt`为准。原型运行在Windows电脑上，手机只开网页，因此无需Android/iOS Build Support、Mac或Xcode。
2. 安装**Python 3.12 x64**，勾选`Add python.exe to PATH`。重开终端运行`python --version`检查。只试玩不需要Node.js，它仅用于开发者运行网页测试。
3. 从[Cloudflare官方发布页](https://github.com/cloudflare/cloudflared/releases)下载`cloudflared-windows-amd64.exe`，改名为`cloudflared.exe`，放到工程`Tools/bin/`下；也可以加入PATH。exe不随Git源码上传。
4. 首次启动连接脚本会根据`Tools/requirements.txt`安装依赖到`Tools/vendor/`，需要联网。组员不需要安装Codex：脚本可以复用已有Codex Python，否则查找PATH中的Python。

官方来源：[Unity指定版本](https://unity.com/releases/editor/whats-new/6000.3.24f1)、[Python Windows下载](https://www.python.org/downloads/windows/)、[Cloudflare安装说明](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/downloads/)。

### 自定义安装位置（按需）

默认Unity Hub安装路径会根据工程版本自动寻找。自定义位置可以在PowerShell指定，示例必须改成真实路径：

```powershell
$env:WAND_UNITY_EDITOR = 'D:\Unity\6000.3.24f1\Editor\Unity.exe'
$env:WAND_PYTHON = 'D:\Python312\python.exe'
$env:WAND_CLOUDFLARED = 'D:\Tools\cloudflared.exe'
```

这些变量只对当前终端和子进程有效，应在同一终端运行后续脚本。桌面双击运行时需使用默认位置或持久环境变量。管理员终端中的防火墙脚本也应选同一个Python。更换Python版本后，关闭服务，将旧`Tools/vendor/`改名备份，再启动重新安装依赖。

## 三、Unity编辑器运行

1. 获取完整源码。Unity Hub → Projects → Add → Add project from disk，选择**同时包含Assets、Packages、ProjectSettings的目录**。在小组仓库中为`prototypes/phone-wand-demo/`，不要选仓库根目录或Assets子目录。
2. 选择**6000.3.24f1**打开，等待导入和编译完成。
3. 双击`Assets/Scenes/PhoneGyro.unity`。不要点击`Phone Gyro/Create demo scene`，那会重新生成场景。
4. 按下一节准备热点和防火墙。
5. 在本工程根目录打开PowerShell，只启动连接服务：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\start.ps1 -NoLaunch
```

6. 回到Unity点击**Play**，切到Game窗口，手机扫码授权。
7. 结束时退出Play，再双击`停止手机连接.cmd`。退出Play不会自动结束连接服务。

不要同时运行独立游戏和编辑器Play，两者默认都占用UDP 5056端口。

## 四、手机热点和扫码连接

1. iPhone打开个人热点，电脑连接该热点。电脑和手机均需联网；确认电脑没有仍连另一个Wi-Fi。
2. 首次使用，右键`允许热点直连防火墙.cmd` → **以管理员身份运行**。它仅为所选Python程序、物理网卡和本地子网放行UDP，覆盖热点被识别为公用网络的情况，不关闭整个防火墙。更换Python路径或网卡后重新运行。
3. 启动服务后，游戏窗口显示二维码；也可在电脑打开`http://127.0.0.1:8765/pair`。
4. iPhone相机扫码，使用**Safari**打开。点击**启用传感器并连接**，允许动作与方向访问。
5. 竖屏握持，顶部朝上、屏幕朝自己。保持初始姿态并校准，等待手机显示**动作已连接**（连接详情中可查看直连状态）。
6. 先转动手机观察朝向，再左右、上下轻挥或向前推，观察移动与回位。

手机不需要安装本地证书。网页能打开不等于动作通道已连上。热点隔离、VPN路由或防火墙可能影响直连，不能保证任意配置下一定连通。

每次启动临时地址和配对令牌可能改变，旧二维码会失效。停止旧服务、重新启动并扫码。手机切后台后如无法恢复，回到页面重新启用或刷新。

多网卡时，可选电脑实际获得的热点IPv4地址，例如：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\start.ps1 -NoLaunch -LanAddress 172.20.10.2
```

不要照抄示例地址，先用`ipconfig`查看Wi-Fi网卡。切换网络后重启服务。启动脚本选出的热点地址同时用于动作UDP套接字和mDNS手机地址发现，避免代理虚拟网卡参与动作协商。VPN接管本地网段时，仍需要允许局域网流量；程序选对网卡不代表系统路由一定正确。

## 五、构建后双击试玩

GitHub源码不包含`Build/`，刚下载的组员需要先构建，任选一种方式：

- **在Unity内**：菜单`Phone Gyro → Build Windows demo`，等待结束。
- **关闭本工程的Unity编辑器后**：双击`构建Windows试玩.cmd`，或在工程根目录执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\build.ps1
```

成功后生成`Build/PhoneGyro.exe`及配套数据。双击`启动手机连接.cmd`即可启动服务和游戏，然后扫码。结束时关闭游戏，双击`停止手机连接.cmd`。

修改C#后需要重新构建独立程序；编辑器Play使用当前源码。分享试玩发行版时，交付整个Build目录及连接脚本、网页和指南，不要只发exe；仍需Python及cloudflared。发行包可单独附在GitHub Release，源码PR不放构建缓存和安装包。

## 六、操作与调节

电脑端未连接时显示扫码步骤和二维码，收到有效动作数据后自动收起二维码；可用“查看连接二维码”再次展开。高级设置默认收起，包含跟随、平滑、位移及诊断参数。手机端依次显示授权、连接、已连接、暂停或中断状态，“连接详情”默认折叠。

游戏界面使用中文提示；圆环仅显示挑战进度、剩余时间和结果，不展示具体角度、半圈或通过阈值。上方技术说明保留当前规则，后续修改规则时同步维护。界面调整未改变旋转、平移和判定算法。

| 控件/标记 | 作用 |
|---|---|
| 手机/电脑校准 | 当前姿态设为初始方向，清除位移和速度 |
| 位移强度 | 整体位移强度；建议先1.0，再对比0.5、1.5 |
| 上下响应 | 上下响应，默认2倍 |
| 挥动位移与自动回位 | 开关挥动位移及自动回位效果 |
| 直接跟随 | 开启时朝向直接跟随；关闭后用平滑速度调平滑 |
| 暂停 / 继续游戏 | 暂停/继续光球练习 |
| 重置本轮 | 清零分数、命中/漏球数并重新开始 |
| 重新校准 | 将当前舒适握姿设为初始朝向，魔杖回位 |

活动范围上限为左右0.75、上下0.75、前后0.65个Unity单位，组合方向共同受椭球边界限制。运行时调节不自动保存；永久改默认值需修改脚本并重新构建。

光球参数在`Assets/Scripts/SwordOrbGame.cs`开头：`spawnIntervalRange`控制生成间隔，`orbSpeedRange`控制飞行速度，二者独立。当前数值见上方功能表，本次布局调整不改变这两项。`TargetOffset`控制目标分布，`FieldCenter`确定场地和圆环中心，`FrameCamera`负责让中下部手柄和完整圆环同时进入画面。

## 七、常见问题

| 现象 | 处理 |
|---|---|
| Unity提示版本不符 | 选6000.3.24f1；更高版本打开并保存可能再次修改工程版本 |
| Build缺失 | 先构建，或`-NoLaunch`启动服务后在编辑器Play |
| Python未找到 | 安装3.12 x64并加入PATH，重开终端，或设置WAND_PYTHON |
| 安装依赖或DLL导入失败 | 核对Python版本、网络和pip；换版本后备份旧vendor再重装 |
| cloudflared缺失 | 核对`Tools/bin/cloudflared.exe`，不要只放下载压缩包 |
| HTTPS地址一直未生成 | 查看`Tools/runtime/tunnel.log`，确认能连接Cloudflare |
| 扫码出现Method Not Allowed或code 1005 | 旧版脚本可能把隧道申请失败日志中的API地址误当成控制网址；更新脚本并停止旧服务、重新启动及扫码。若仍提示隧道超时，需先恢复Cloudflare连接 |
| 8765端口占用 | 先运行本工程停止脚本；不要重复启动服务，必要时核对占用进程 |
| 5056端口占用 | 关闭另一份独立程序或编辑器Play |
| 网页打开但无动作 | Safari授权，确认电脑连手机热点，等待局域网直连；检查防火墙及VPN路由 |
| 一直等待局域网直连 | 关闭旧控制页、重新扫码启用；查看页面底部“连接诊断”。切换VPN或网络后必须重新建立连接；本机`/info`中的rtc字段提供电脑端与手机端协商状态，不代表只凭一个状态就能确定故障原因 |
| 没有权限提示 | 用Safari打开当前HTTPS地址，点启用按钮；手机不能用电脑localhost地址 |
| 仅旋转，平移无反应 | 看是否提示仅朝向、加速度是否变化；检查运动权限，尝试短促轻挥 |
| 上下响应弱 | 提高上下响应并校准；真实设备需本人调手感 |
| 网页仍显示旧状态 | 停止旧服务、重启、重新扫码刷新；换网络也需如此 |
| 出球仍慢 | 重新构建再开exe；修改源码不会改变旧的独立程序 |

## 八、目录与通信

| 路径 | 用途 |
|---|---|
| `Assets/Scenes/PhoneGyro.unity` | Unity入口场景 |
| `Assets/Scripts/PhoneGyroDemo.cs` | 姿态接收、坐标转换、校准、二维码和调节界面 |
| `Assets/Scripts/WandAppearance.cs`、`Assets/Resources/WandWood.shader` | 木质魔杖三维网格与木纹材质；仅负责显示，不参与控制或判定 |
| `Assets/Scripts/WandMotion.cs` | 虚拟位移、噪声死区、限幅和回位 |
| `Assets/Scripts/SwordOrbGame.cs` | 光球与迎面圆环的显示、扫掠接触检测和计分 |
| `Assets/Scripts/CircleProgress.cs` | 观察魔杖实际朝向，累计画面中不同有效圆弧；不控制魔杖姿态 |
| `Assets/Scripts/RingSequence.cs` | 光球、清场、圆环三个阶段计时和互斥，通过或超时立即恢复光球 |
| `Assets/Editor/GyroProjectSetup.cs` | 编辑器自测与构建入口 |
| `Packages/`、`ProjectSettings/` | 依赖锁文件和工程配置 |
| `Tools/relay.py` | HTTP/WSS协商、WebRTC接收和UDP转发 |
| `Tools/lan_rtc.py` | 将WebRTC套接字和mDNS地址发现限定到选中的热点网卡；仅作用于本项目进程 |
| `Tools/web/` | 手机页面、传感器权限和发送逻辑 |
| `Tools/network.ps1` | 网卡及Python、Unity、cloudflared路径选择 |
| `Tools/start.ps1`、`stop.ps1` | 启停本项目服务进程 |
| `Tools/build.ps1` | 使用指定Unity版本构建Windows程序 |
| `Tools/allow-hotspot.ps1` | 管理项目局域网UDP防火墙规则 |
| `Tools/test_*` | 合成输入与集成测试 |
| `Tools/bin/` | 本机cloudflared，exe忽略，只提交目录说明 |
| `Tools/vendor/`、`Tools/runtime/` | 自动安装依赖、临时地址与日志，不上传 |
| `Build/`、`Library/`、`Logs/` | 构建、缓存和日志，不上传 |

```text
手机浏览器 ── HTTPS/WSS：网页与初次协商 ── 临时隧道 ── 127.0.0.1:8765
手机传感器 ── WebRTC：仅局域网动作 ── Python relay ── UDP 127.0.0.1:5056 ── Unity
Unity状态 ── UDP 127.0.0.1:5057 ── Python relay
```

只有本机UDP 5056/5057使用回环地址；WebRTC接收需要局域网UDP防火墙规则。未建立直连或1.5秒未收到直连回应时暂停，不通过公网WebSocket兜底。健康直连建立后，公网协商断开不立即中断动作，但重新加载/配对仍需公网。页面RTT不是动作到屏幕的完整延迟。

## 九、开发检查与协作

```powershell
# 网页逻辑测试，无需手机，需Node.js
node .\Tools\test_orientation.mjs
# Unity自测随Tools/build.ps1执行
# 另开终端运行独立程序并使用隔离端口，再运行移动测试
.\Build\PhoneGyro.exe -posePort 15056 -ackPort 15057 -orbsOnly
python .\Tools\test_wand_live.py
```

`test_ring_live.py`检查实际程序中的顺逆时针物理旋转、XYZ平移、180°阈值、更远的圆环起点、4秒飞近、成功或5秒超时后当帧出球，以及成功后蓝色圆环短暂保留并按时隐藏、颜色与光球一致且不阻塞出球。用一个新启动的`-circleChallenge`实例运行；支持`pass`、`reverse`、`early`、`timeout`，其中`early`验证圆环还未飞到近处时通过也立即继续。文件头提供端口和参数。`-orbsOnly`与`-circleChallenge`用于隔离开发测试，日常双击启动时无需填写。

`test_ring_alignment_live.py`使用默认交替玩法，检查持有非零朝向和平移时进入圆环不跳变、第一下转动与回中仍按普通三维姿态跟随，以及圆环前、过程中和结束后控制一致、成功后立即继续。用隔离端口启动新程序后执行`python Tools/test_ring_alignment_live.py PLAYER_LOG`，启动参数见脚本开头。上述输入均为模拟数据，真机手感仍需实际试玩。

`python Tools/test_lan_rtc.py 电脑热点IPv4`检查实际ICE候选仅来自指定网卡，并通过该网卡完成一次mDNS发布与查询。`lan_rtc.py`适配已固定版本的aiortc/aioice；升级这两个依赖时，重新运行此项和`test_rtc.py`。本机测试通过仍需用真实手机确认扫码、动作数据及Unity回执。

`test_orb_live.py`和`test_rtc.py`分别说明了光球与WebRTC测试前提，先读文件头。合成输入不能代替iPhone热点、权限、传感器方向、动作手感和端到端延迟验收。

提交Assets及对应.meta、Packages、ProjectSettings、工具源码、依赖清单与文档。保留.gitignore；不提交本地.git、Library、Build、vendor、runtime、安装包或配对链接。

本目录作为独立原型维护。迁入正式游戏时另开整合PR，说明场景、脚本、协议、端口和依赖迁移方案，并同步根README及CONTRIBUTING目录表。不要直接覆盖正式工程或复制同名脚本到正式Assets。

AI辅助范围及实际核验情况写入PR。作者先自查，其他组员再审核；未做的真机测试写“待验证”。
