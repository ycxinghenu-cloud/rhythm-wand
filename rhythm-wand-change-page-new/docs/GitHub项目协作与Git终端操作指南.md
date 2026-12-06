# GitHub项目协作与Git终端操作指南
## 1. Git 与 GitHub 的区别
- **Git**：安装在本地电脑上的版本控制工具，负责记录文件变化、创建分支、合并代码和回退版本。
- **GitHub**：托管 Git 仓库的在线平台，提供远程仓库、Pull Request、Issue、代码审查、权限管理和自动化测试等能力。
二者关系如下：
```text
本地项目目录
   ↓ Git 管理
本地仓库
   ↓ push/pull
GitHub远程仓库
   ↓ Pull Request
团队审查、测试与合并
```
## 2. Git 的四个重要区域
```text
工作区 → 暂存区 → 本地仓库 → GitHub 远程仓库
       git add   git commit    git push
```
### 2.1 工作区（Working Tree）
工作区就是当前直接编辑文件的项目目录。修改文件后，变化首先只存在于工作区。
### 2.2 暂存区（Staging Area）
暂存区用于选择下一次提交要包含的变化：
```bash
git add
```
`git add` 不是上传，也不是最终提交，而是在组织下一次提交的内容。
### 2.3 本地仓库（Local Repository）
执行以下命令后，暂存内容会形成一条本地提交记录：
```bash
git commit
```
此时 GitHub 上还看不到这条提交。
### 2.4 远程仓库（Remote Repository）
执行以下命令后，本地提交才会上传到 GitHub：
```bash
git push
```
## 3. 第一次使用 Git
### 3.1 检查 Git
```bash
git --version
```
能够显示版本号，说明 Git 已安装。
### 3.2 配置提交身份
```bash
git config --global user.name "Your Name"
git config --global user.email "your-email@example.com"
```
查看全局配置：
```bash
git config --global --list
```
建议邮箱与 GitHub 账户绑定的邮箱一致。如果只想对当前项目设置身份，则去掉 `--global`：
```bash
git config user.name "Your Work Name"
git config user.email "work@example.com"
```
### 3.3 配置默认分支名
```bash
git config --global init.defaultBranch main
```
### 3.4 配置换行符
Windows常用：
```bash
git config --global core.autocrlf true
```
macOS 和 Linux 一般使用：
```bash
git config --global core.autocrlf input
```
团队还可以通过 `.gitattributes` 统一换行符：
```gitattributes
* text=auto
*.sh text eol=lf
*.bat text eol=crlf
```
## 4. 连接 GitHub：HTTPS 与 SSH
### 4.1 HTTPS
```bash
git clone https://github.com/owner/project.git
```
HTTPS 配置简单。认证时通常使用浏览器登录、凭据管理器或 Personal Access Token，而不是 GitHub 账户密码。
### 4.2 SSH
```bash
git clone git@github.com:owner/project.git
```
生成 SSH 密钥：
```bash
ssh-keygen -t ed25519 -C "your-email@example.com"
```
在Windows PowerShell中查看公钥：
```powershell
Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub
```
把公钥添加到GitHub的SSH Keys后，测试连接：
```bash
ssh -T git@github.com
```
注意：
- `id_ed25519` 是私钥，不能分享或提交。
- `id_ed25519.pub` 是公钥，可以添加到 GitHub。
- 不要把访问令牌、密码或私钥放入仓库。
## 5. 获取项目
### 5.1 作为仓库成员直接克隆
```bash
git clone https://github.com/owner/project.git
cd project
git remote -v
```
`origin` 通常是克隆时自动创建的远程仓库别名。
### 5.2 使用Fork参与外部项目
当你没有原仓库的直接写入权限时，可以：
1. 在 GitHub 上点击 **Fork**。
2. 克隆自己账户下的 Fork。
3. 把原仓库添加为 `upstream`。
```bash
git clone https://github.com/owner/project.git
cd project
git remote add upstream https://github.com/owner/project.git
git remote -v
```
此时：
- `origin` 指向自己的 Fork。
- `upstream` 指向原项目仓库。
同步原项目：
```bash
git fetch upstream
git switch main
git merge upstream/main
git push origin main
```
## 6. 标准团队协作流程
```text
更新main
   ↓
创建功能分支
   ↓
修改、测试并提交
   ↓
同步远程最新变化
   ↓
推送功能分支
   ↓
创建Pull Request
   ↓
代码审查和自动化测试
   ↓
合并到 main
```
### 6.1 更新主分支
```bash
git switch main
git pull --ff-only
```
`--ff-only` 只允许快进更新，可以避免 `git pull` 意外创建额外的合并提交。
也可以把下载和合并分开：
```bash
git fetch origin
git merge --ff-only origin/main
```
- `git fetch`：下载远程分支和提交信息，但不修改当前工作区。
- `git pull`：通常相当于先 `fetch`，再执行合并或变基。
### 6.2 创建任务分支
```bash
git switch -c feature/user-login
```
常见分支命名：
```text
feature/user-login
fix/payment-timeout
docs/api-guide
refactor/order-service
test/login-validation
```
不要直接在 `main` 上开发。一个分支最好只负责一个明确任务。
### 6.3 修改并检查工作区
```bash
git status
git diff
```
`git status` 应当频繁使用，它会显示：
- 当前分支；
- 哪些文件发生了变化；
- 哪些文件已经暂存；
- 哪些文件尚未跟踪；
- 当前是否存在冲突。
`git diff` 显示尚未暂存的具体变化。
### 6.4 选择要提交的内容
添加单个文件：
```bash
git add src/login.py
```
添加多个明确文件：
```bash
git add src/login.py tests/test_login.py
```
添加当前目录中的所有变化：
```bash
git add .
```
提交前应再次检查：
```bash
git status
git diff --staged
```
`git add .` 虽然方便，但可能误加入 `.env`、日志、数据库、构建产物或临时文件。更推荐明确选择文件。

误把文件加入暂存区时：
```bash
git restore --staged path/to/file
```
此命令只取消暂存，不删除工作区中的修改。
### 6.5 创建提交
```bash
git commit -m "feat: add user login validation"
```
好的提交应当：
- 只解决一个相对独立的问题；
- 能够正常运行或通过测试；
- 提交信息清楚；
- 不混入无关格式化或调试代码。
常见提交类型：
```text
feat: 新功能
fix: 修复问题
docs: 文档变化
test: 测试变化
refactor: 重构
style: 不影响逻辑的格式调整
chore: 工具、构建或维护工作
perf: 性能优化
```
例如：
```bash
git commit -m "fix: handle expired authentication token"
```
避免只写 `update`、`修改代码`、`fix bug` 或 `test`，因为这些信息无法说明具体变化。
### 6.6 推送功能分支
第一次推送：
```bash
git push -u origin feature/user-login
```
`-u` 会建立本地分支与远程分支之间的跟踪关系。以后可以直接执行：
```bash
git push
```
### 6.7 创建 Pull Request
在GitHub上创建Pull Request，通常选择：
```text
base: main
compare: feature/user-login
```
PR 描述示例：
```markdown
## 做了什么
- 添加登录参数验证
- 添加错误提示
- 补充单元测试
## 为什么修改
修复无效邮箱导致服务器异常的问题。
## 如何验证
1. 运行测试
2. 提交正确邮箱，确认登录成功
3. 提交错误邮箱，确认返回 400
## 关联任务
Closes #123
```
Pull Request 不只是“申请合并”，还用于：
- 展示代码差异；
- 运行自动化测试；
- 进行代码审查；
- 讨论实现方案；
- 留下技术决策记录。

### 6.8 根据审查意见修改
无需重新创建PR。在原功能分支继续修改并推送即可：
```bash
git add src/login.py
git commit -m "fix: improve login error handling"
git push
```
新提交会自动进入原来的 PR。

### 6.9 合并后清理分支
```bash
git switch main
git pull --ff-only
git branch -d feature/user-login
```
删除远程分支：
```bash
git push origin --delete feature/user-login
```
如果 Git 认为本地分支没有合并，会拒绝 `-d`。只有确认内容不再需要时，才考虑强制删除：
```bash
git branch -D feature/user-login
```
## 7. 分支、提交和HEAD
分支本质上是一个指向某次提交的可移动指针：
```text
A──B──C  main
       \
        D──E  feature/login
```
`HEAD` 通常表示当前所在的分支或提交。
查看当前分支和提交历史：
```bash
git branch --show-current
git log --oneline --graph --decorate --all
```
## 8. 同步队友的修改
假设你正在 `feature/user-login` 开发，而队友已经更新了 `main`：
```bash
git fetch origin
```
之后可以选择合并或变基。
### 8.1 使用merge
```bash
git switch feature/user-login
git merge origin/main
```
优点：
- 不改写已有提交；
- 对共享分支更安全；
- 操作比较直观。
缺点是可能产生较多合并提交。

### 8.2 使用rebase
```bash
git switch feature/user-login
git rebase origin/main
```
优点是提交历史比较线性。缺点是会改写提交，因此不应随意用于多人共用的分支。
如果变基前的提交已经推送到自己的远程功能分支，更新时通常需要：
```bash
git push --force-with-lease
```
不要轻易使用：
```bash
git push --force
```
`--force-with-lease` 会确认远程没有出现你不知道的新提交，相对更加安全。
重要原则：不要对其他人正在使用的公共分支执行 rebase，也不要强制推送 `main`。
## 9. 处理合并冲突
当两个人修改同一文件的同一区域时，Git 可能无法自动判断应该保留哪一份，从而产生冲突：
```text
<<<<<<< HEAD
return "Login failed"
=======
return "Invalid username or password"
>>>>>>> origin/main
```
其中：
- `<<<<<<< HEAD` 到 `=======` 是当前一侧的内容；
- `=======` 到 `>>>>>>>` 是另一侧的内容。
理解两边逻辑后，手动编辑为最终结果，并删除冲突标记：
```python
return "Invalid username or password"
```
然后标记冲突已经解决：
```bash
git add path/to/conflicted-file
```
如果正在merge：
```bash
git commit
```
如果正在rebase：
```bash
git rebase --continue
```
放弃当前操作：
```bash
git merge --abort
git rebase --abort
```
解决冲突后必须重新运行测试。不要机械选择“当前版本”或“传入版本”，因为两边可能都有必要的逻辑。
## 10. 暂存未完成的工作
需要临时切换分支时，可以使用 stash：
```bash
git stash push -m "unfinished login validation"
git stash list
git stash pop
```
只恢复但保留 stash：
```bash
git stash apply
```
连同未跟踪的新文件一起保存：
```bash
git stash push -u -m "unfinished work"
```
如果工作比较重要，也可以创建一个临时提交。提交通常比 stash 更容易追踪，但最终合并前应整理 WIP 提交。
## 11. 撤销操作：restore、reset 与 revert
### 11.1 丢弃尚未暂存的文件修改
```bash
git restore path/to/file
```
这会覆盖未提交的工作区修改。执行前建议先查看：
```bash
git diff path/to/file
```
### 11.2 取消暂存
```bash
git restore --staged path/to/file
```
修改仍然保留在工作区。
### 11.3 修改最近一次提交
如果提交还没有公开，可以修改最近一次提交：
```bash
git commit --amend
```
补加遗漏文件但保留原提交信息：
```bash
git add forgotten-file
git commit --amend --no-edit
```
`amend` 会生成新的提交 ID。如果旧提交已经推送到共享分支，应谨慎使用。
### 11.4 安全撤销已公开的提交
```bash
git revert <commit-id>
```
例如：
```bash
git revert 91a204c
```
它不会删除原提交，而是创建一条反向修改的新提交。对于已经推送或合并的提交，优先使用 `revert`。
### 11.5 使用 reset 移动本地分支
撤销最近一次提交，但把修改保留在暂存区：
```bash
git reset --soft HEAD~1
```
撤销提交，把修改保留在工作区：
```bash
git reset HEAD~1
```
丢弃提交以及对应的文件修改：
```bash
git reset --hard HEAD~1
```
`--hard` 具有破坏性。简单判断原则：
- 撤销尚未公开的本地提交，可以考虑 `reset`。
- 撤销已经推送或合并的提交，应使用 `revert`。
## 12. `.gitignore` 的正确使用
`.gitignore` 用于声明不应由 Git 跟踪的文件：
```gitignore
# 环境变量
.env
.env.local

# Python
__pycache__/
*.pyc
.venv/

# Node.js
node_modules/
dist/

# IDE
.vscode/
.idea/

# 日志
*.log
```
如果文件已经被 Git 跟踪，后来加入 `.gitignore` 不会自动取消跟踪。需要执行：
```bash
git rm --cached .env
```
取消跟踪目录但保留本地文件：
```bash
git rm -r --cached directory-name
```
敏感信息一旦提交，之后删除文件仍不能清除 Git 历史。访问令牌如果被误提交，应立即：
1. 在服务端撤销或轮换令牌；
2. 清理 Git 历史；
3. 通知团队成员重新同步仓库。
## 13. Issue、PR 与任务管理
良好的 Issue 通常包含：
- 问题背景；
- 工作目标；
- 验收条件；
- 截图或错误日志；
- 技术限制；
- 负责人；
- 标签和里程碑。
可以让 Issue、分支、提交和 PR 相互关联：
```text
Issue：#123
分支：fix/123-login-timeout
提交：fix: handle login timeout
PR 描述：Closes #123
```
PR 描述中写入 `Closes #123` 或 `Fixes #123`，合并后 GitHub 可以自动关闭对应 Issue。
## 14. 推荐的团队规则
### 14.1 保护主分支
可为 `main` 配置以下保护规则：
- 禁止直接 push；
- 必须通过 Pull Request；
- 至少一名成员批准；
- 自动化测试必须通过；
- 审查意见必须解决；
- 禁止强制推送；
- 按需要求提交签名或线性历史。
### 14.2 统一PR合并方式
GitHub 常见三种方式：
1. **Create a merge commit**：保留完整分支结构，并创建合并提交。
2. **Squash and merge**：把一个 PR 的多个提交压缩成一条提交。
3. **Rebase and merge**：依次把提交放到主分支末端，不创建合并提交。
团队应约定主要策略。对于功能分支中小提交或 WIP 提交较多的项目，`Squash and merge` 通常比较易于维护。
### 14.3 保持小型提交和小型 PR
小型PR更容易审查、测试、回滚和快速合并，也能降低冲突概率。每个 PR 应只解决一个主题，不要混入无关重构、全项目格式化或依赖升级。
## 15. 代码审查要点
代码审查应关注：
- 是否符合需求；
- 是否存在安全问题；
- 边界条件是否得到处理；
- 是否破坏已有功能；
- 命名和结构是否清晰；
- 是否存在重复代码；
- 测试是否充分；
- 错误处理是否合理；
- 是否包含敏感信息；
- 文档和接口是否同步更新。
审查意见应该具体且可执行。例如：
```text
这里在 token 为空时会访问 token.expire_time，可能触发异常。
建议先处理 token is None，并补充一个无 token 的测试。
```
## 16. 常用命令速查
### 查看状态与差异
```bash
git status
git diff
git diff --staged
git log --oneline --graph --decorate --all
```
### 分支操作
```bash
git branch
git branch -a
git switch main
git switch -c feature/example
git branch -d feature/example
```
### 提交操作
```bash
git add path/to/file
git add .
git commit -m "feat: add example"
git commit --amend
```
### 远程同步
```bash
git remote -v
git fetch origin
git pull --ff-only
git push
git push -u origin feature/example
```
### 合并与变基
```bash
git merge origin/main
git rebase origin/main
git merge --abort
git rebase --continue
git rebase --abort
```
### 撤销与恢复
```bash
git restore file
git restore --staged file
git revert <commit-id>
git reflog
```
### 临时保存
```bash
git stash push -u -m "unfinished work"
git stash list
git stash pop
```
## 17. 一次完整的操作示例
假设要完成 Issue #42：增加用户名长度验证。
```bash
git switch main
git pull --ff-only
git switch -c fix/42-username-validation
```
修改代码后检查变化：
```bash
git status
git diff
```
运行项目测试，例如：
```bash
npm test
```
或者：
```bash
pytest
```
确认无误后：
```bash
git add src/user.py tests/test_user.py
git diff --staged
git commit -m "fix: validate username length"
```
同步主分支最新变化：
```bash
git fetch origin
git rebase origin/main
```
如果没有冲突：
```bash
git push -u origin fix/42-username-validation
```
然后创建PR：
```text
标题：fix: validate username length
内容：
- 限制用户名长度为 3～30 个字符
- 添加过短和过长用户名的测试
- 修复 #42
Closes #42
```
PR 合并后清理分支：
```bash
git switch main
git pull --ff-only
git branch -d fix/42-username-validation
```
## 18. 终端操作的安全习惯
执行可能改变历史或丢失修改的命令前，先运行：
```bash
git status
git diff
git log --oneline --decorate -10
```
尤其谨慎使用：
```bash
git reset --hard
git clean -fd
git push --force
git branch -D
```
建议形成以下习惯：
1. 经常执行 `git status`。
2. `git add .` 后执行 `git diff --staged`。
3. 提交前运行测试。
4. 推送前同步远程变化。
5. 不直接在 `main` 上开发。
6. 不向公共分支强制推送。
7. 对已公开的错误提交使用 `git revert`。
8. 必须强制更新个人分支时使用 `--force-with-lease`。
9. 一个提交只完成一件事。
10. 不提交密码、令牌、私钥和 `.env`。
11. 不确定时先创建分支或提交备份，不要直接运行破坏性命令。
12. 误操作后先查看 `git reflog`。

## 19. 使用 reflog恢复误操作

`git reflog` 会记录本地 `HEAD` 的移动历史：
```bash
git reflog
```
例如：
```text
91a204c HEAD@{0}: reset: moving to HEAD~1
7a98bd2 HEAD@{1}: commit: feat: add login validation
```
如果误执行了 reset，可以先从旧提交创建恢复分支：
```bash
git switch -c recovery-login 7a98bd2
```
这样可以先把提交重新挂到一个分支上，再检查和恢复内容。
## 20. 推荐给初学团队的简化规范
```text
主分支：main
开发方式：每个任务创建独立分支
分支格式：feature/*、fix/*、docs/*
提交格式：feat:、fix:、docs:、test:、refactor:
合并要求：必须创建 Pull Request
审查要求：至少一人批准
测试要求：自动化测试通过
合并方式：Squash and merge
禁止行为：直接 push main、force push main、提交密钥
```
建议形成肌肉记忆的日常流程：
```bash
git switch main
git pull --ff-only
git switch -c feature/my-task

# 修改代码
git status
git diff
git add <明确的文件>
git diff --staged
git commit -m "feat: describe the change"
git fetch origin
git rebase origin/main
git push -u origin feature/my-task
```
之后创建 Pull Request、接受审查、通过自动化测试并完成合并，就构成了现代 GitHub 团队协作的完整闭环。
