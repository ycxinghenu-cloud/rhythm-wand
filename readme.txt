律动魔杖（Rhythm Wand）｜题目一第6组源代码提交说明

一、工程与版本
本项目以手机作为体感魔杖，在电脑端运行单人或双人节奏游戏。电脑浏览器负责选曲、选地图、配对和结算，Unity程序负责呈现战斗场景、判定音符和计分。
仓库：https://github.com/ycxinghenu-cloud/rhythm-wand
分支：main。本说明对应的游戏源码基线为568aa4e。使用Git克隆时，可在根目录运行git log --oneline查看提交记录。

二、直接运行（Windows 10/11，64位）
1. 在GitHub的main分支点击Code → Download ZIP，将整个ZIP解压到新的可写目录。保留windows-x64文件夹和其中所有分卷，建议预留5GB磁盘空间。
2. 电脑连接手机热点或与手机连接同一局域网，并保持联网。扫码配对使用https://play.rhythmwand.dev，手机动作通过局域网传输。
3. 双击根目录“启动整合试玩.cmd”。首次运行会校验并展开随包提供的游戏程序、Python和连接依赖，随后打开电脑菜单。以后的启动会复用已展开的文件。菜单地址为http://127.0.0.1:8766/。
4. 在电脑菜单选择模式、曲目和地图。单人用手机扫P1，双人分别扫P1、P2。手机打开控制页后点击“启用传感器并连接”，按提示授权并校准。电脑端启动游戏，确认对应席位就绪后开始本轮。
5. 曲目结束后在电脑浏览器查看本局成绩，也可从主菜单进入“战绩查询”。结束使用时可在主菜单点击“退出游戏”；如需单独停止本机连接服务，可双击“停止网页连接.cmd”。

三、源码目录与主要文件
以下路径均相对于本说明所在的工程根目录。

Unity_Project_MusicGame/                       用Unity Hub打开的工程目录，含Assets、Packages和ProjectSettings。
Unity_Project_MusicGame/Assets/MusicGameMotionDemo/Scripts/
                                              手机输入与魔杖控制。BrowserWandController.cs负责将输入映射到画面中的魔杖。
Unity_Project_MusicGame/Assets/MusicGameMotionDemo/Scripts/Notes/
                                              音符、计分和回合流程。判定从NoteTimeline.cs读起，回合控制从ShrinkingNoteGame.cs读起。
Unity_Project_MusicGame/Assets/StreamingAssets/Notes/
                                              三首正式谱面的JSON，定义音符出现时间、位置和施法阶段。
Unity_Project_MusicGame/Assets/PVEEnvironment/  战斗场景、Boss表现和魔咒特效。
Unity_Project_MusicGame/Assets/MusicGameMotionDemo/Editor/
                                              Unity编辑器工具与构建检查。Windows构建入口为PveNotesBuild.cs。
browser/web/desktop/                          电脑网页的菜单、曲库、配对、结算和战绩界面，主入口为host.html和host.js。
browser/web/phone.html                        手机控制页入口，用于传感器授权、校准和施法按键。
browser/relay.py、browser/lan_rtc.py           电脑端本地服务、局域网动作通道及向Unity转发输入。
browser/hosted/、browser/room_bridge.py        云端房间配对服务及本机与房间的连接。使用现有配对地址即可启动游戏。
browser/result_history.py                     本机战绩读写。运行后默认保存到browser/runtime/result-history.json。
browser/requirements.txt                      电脑连接服务的Python依赖。云服务依赖另见browser/hosted/requirements.txt。
browser/test_*.mjs、browser/test_*.py          网页与本地服务的自动检查，包括配对、连接恢复、结算和战绩。

四、修改与核查
开发者重新构建需要Unity6000.3.24f1及Windows构建支持。修改Unity脚本、谱面或资源后，关闭游戏和该工程的Unity编辑器，再双击“重新构建整合试玩.cmd”。如果直接使用已有游戏程序，画面和判定可能仍是上一次构建的版本。
已安装Node.js的开发者可在工程根目录运行node browser/test_results.mjs检查结算与返回流程，运行node browser/test_pairing.mjs检查电脑配对页。手机扫码和动作传输可按第二节在实机上检查。
游戏规则详见README.md，网络部署与故障排查见browser/README.md。
项目的AI使用说明见根目录《AI使用说明汇总.txt》。