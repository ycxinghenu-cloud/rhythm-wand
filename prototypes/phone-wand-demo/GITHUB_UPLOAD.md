# 上传到rhythm-wand小组仓库

将本工程作为独立原型加入`prototypes/phone-wand-demo/`，不覆盖`Unity_Project_MusicGame/`或仓库原来的`unity/`。本地工程已有独立Git历史，不要把它的`.git`复制进小组仓库。

## 1. 本次准备的内容

- 6000.3.24f1完整Unity源码、.meta、依赖与配置。
- 出球间隔1.75～2.5秒；飞行速度保持2.4～2.8。
- 手机网页、Python服务、构建和启动脚本。
- 使用指南、验证记录和上传说明。
- 未自动commit、push或创建PR。

干净源码位于本次交付的`tmp/rhythm-wand-upload-20261016/prototypes/phone-wand-demo/`。它不包含.git、Library、Build、vendor、runtime或cloudflared.exe。这是本次修改的快照；以后再改源码，旧快照不会自动更新。

## 2. 先处理小组仓库已有修改

在GitHub Desktop选择rhythm-wand，查看Changes。本次检查时，仓库中已有正式Unity工程配置及.slnx的未提交修改，不能混入原型PR。

先确认这些改动用途：需要保留的按原任务妥善提交或存放；不确定时先停在这里，不要点Discard changes，不要执行reset。原任务妥善处理后再切分支。

## 3. GitHub Desktop操作

1. 切到`main`，点Fetch origin；有更新再Pull origin。
2. Current branch → New branch，创建`feature/phone-wand-demo`。
3. 打开仓库文件夹，创建`prototypes`，把准备好的整个`phone-wand-demo`目录复制进去。结果应为：

```text
rhythm-wand/
  Unity_Project_MusicGame/       原正式工程
  prototypes/
    phone-wand-demo/             本次完整原型
      .gitignore
      Assets/
      Packages/
      ProjectSettings/
      Tools/
      README.md
      GITHUB_UPLOAD.md
      VALIDATION.md
      启动手机连接.cmd
      停止手机连接.cmd
      构建Windows试玩.cmd
      允许热点直连防火墙.cmd
```

4. 按下一节同步仓库根README.md和CONTRIBUTING.md。
5. 检查Changes，应主要是上述原型目录和两份根文档；不要勾选无关正式工程配置或缓存，确认新脚本的.meta在列表中。
6. Summary：`feat: 添加手机体感魔杖原型和使用指南`。点击Commit to feature/phone-wand-demo。Commit只保存在本地。
7. 点击Publish branch；后续更新用Push origin。
8. Preview Pull Request，确认`base: main`、`compare: feature/phone-wand-demo`，填写下文PR描述并创建。
9. 请另一名有写入权限的组员按README运行、检查Files changed并提交Approve。审核通过后按仓库规则合并。
10. 合并后切回main并Pull，确认没有后续工作再删任务分支。PR编号由GitHub分配，无需自己加#编号。

不要把整个工程拖进GitHub网页上传，网页不会按本地.gitignore自动筛选。使用Desktop或Git命令提交已核对的文件。

## 4. 根文档同步内容

在根README适当位置加入：

```markdown
## 手机体感魔杖原型

- 路径：`prototypes/phone-wand-demo/`，Unity 6000.3.24f1。
- 功能：手机朝向控制、有限挥动位移、舒适范围光球、完整圆环挑战及局域网动作传输。
- [使用指南](prototypes/phone-wand-demo/README.md)
- 这是独立技术原型，暂未整合到正式游戏Node.js网关；正式游戏入口仍为`Unity_Project_MusicGame/`。
```

在CONTRIBUTING目录表加入以下两行，保留原来的其他规则：

```markdown
| `prototypes/` | 独立技术原型及可行性验证 | 各原型说明入口、环境、验证情况及与正式工程的关系；整合或移除时同步目录表 |
| `prototypes/phone-wand-demo/` | 完整手机体感魔杖、舒适范围光球和圆环挑战Unity原型，版本6000.3.24f1 | 从此目录打开；使用自己的Python/WebRTC服务；暂未接入正式网关；不提交缓存、构建和本地运行数据 |
```

## 5. PowerShell操作（替代Desktop）

先处理现有未提交修改，再依次执行。任一步报错先解决，不盲目执行后续命令。

```powershell
Set-Location 'C:\Users\28976\Desktop\文档6\软件工程导论\Github\rhythm-wand'
git status
# 确认原有修改已妥善处理，工作区干净后再执行：
git switch main
git pull --ff-only origin main
git switch -c feature/phone-wand-demo
```

按第3节复制目录、第4节修改根文档，然后：

```powershell
git status --short
git add -- prototypes/phone-wand-demo README.md CONTRIBUTING.md
git diff --cached --check
git diff --cached --stat
git diff --cached
# 确认暂存区仅含本任务内容后：
git commit -m "feat: 添加手机体感魔杖原型和使用指南"
git push -u origin feature/phone-wand-demo
```

git add只指定本任务路径，但仍须检查暂存区是否已有其他任务文件。之后在GitHub创建PR，目标main，请组员审核。不要给小组仓库重复git init，不要强制推送main。

## 6. PR描述模板

按实际结果填写占位内容，未做的测试不要写通过。

```markdown
## 关联任务
- 手机体感控制与光球练习原型；关联Issue：未建立（有则填真实编号）。

## 修改内容
- 在prototypes/phone-wand-demo加入独立完整Unity工程，指定6000.3.24f1。
- 包含旋转朝向、有限挥动位移、自动回位、手柄上方扁椭圆光球范围和完整圆环挑战。
- 出球间隔1.75～2.5秒；速度保持2.4～2.8。
- 加入使用、构建、热点连接及排错指南，同步根目录说明。

## 验证
- 自动检查记录：见prototypes/phone-wand-demo/VALIDATION.md。
- 提交者自查环境：[填写Windows、Unity、手机及浏览器版本]。
- 提交者操作及结果：[填写实际打开、扫码、动作和光球测试；未做则写待验证]。

## 已知问题
- 未整合到正式游戏及Node.js网关；一次一部手机。
- 虚拟位移不代表现实距离；热点、传感器权限和手感需实机核验。
- 网页加载和初次协商需公网，动作仅走局域网。

## AI辅助与人工核验
- 工具及范围：Codex辅助版本调整、光球频率修改、脚本可移植性整理、文档和自动检查。
- 提交者本人修改：[如未手工修改，写“未手工修改AI生成内容”，并如实填写下方自查]。
- 提交者自查及结果：[实际完成的内容]。
- 其他组员PR审核：待审核；审核人在Review记录意见与结果。
```

参考：[GitHub添加本地代码](https://docs.github.com/en/migrations/importing-source-code/using-the-command-line-to-import-source-code/adding-locally-hosted-code-to-github)。本工程加入现有仓库，所以使用新分支和子目录，不按新建远程仓库的步骤重复初始化。
