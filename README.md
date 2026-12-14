# CYANHEM

**让 Codex 负责规划和审阅，让 Antigravity 负责实现。** 一款中文 Windows 桌面工具，用本机 CLI 完成从任务拆解、实施、验证到独立终审的多轮协作。

[下载 Windows EXE](https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe) · [发布记录](https://github.com/Yuer-1218/CYANHEM/releases) · [工作流设计与参考项目](docs/workflow.md) · [MIT](LICENSE)

![CYANHEM 新建协作界面](docs/welcome.png)

## 第一次运行

1. 在 Windows 10 或 11 上运行 `CYANHEM.exe`，需要 .NET Framework 4.8。公开构建未签名，可在发布页核对 SHA-256，或从源码构建。
2. 点击左下角「本地演示」。约 13 秒内就能看到模拟任务因缺少空状态被退回，补测后通过终审。演示无需登录，不调用模型。
3. 实际任务需要本机能运行 `codex.exe` 和 `agy.exe`。分别安装 [Codex CLI](https://developers.openai.com/codex/cli/) 和 [Antigravity CLI](https://antigravity.google/)，通过 `codex login status` 和 `agy login --status` 确认登录。安装后重启 CYANHEM。
4. 新建协作，选一个有备份的项目，写清目标、约束和验收标准。可填一条验证命令，例如 `npm.cmd test`。创建会话后点「开始协作」，核对项目和权限。

> 试试这个任务  
> 给任务列表增加全部、已完成和未完成三种筛选。保留现有排序和存储格式。没有匹配项时显示空状态。补充筛选和重置测试，验证刷新后原有数据仍能正常加载。

## 一轮协作会发生什么

| 阶段 | 角色 | 通过条件 |
| --- | --- | --- |
| 规划 | Codex 只读 | 生成 1 至 12 条编号验收项及实施计划 |
| 实施 | Antigravity | 修改项目并交接文件、测试结果和剩余风险 |
| 本地验证，可选 | Windows PowerShell | 用户指定的命令退出码为 0，否则返工 |
| 逐项复审 | Codex 只读 | 每个编号恰好一次，结论和证据完整一致 |
| 独立终审，默认开启 | 全新 Codex 会话 | 根据目标、清单、项目和验证结果再次独立检查 |

复审和终审均可退回实施。关闭「独立终审」可节省一次调用。没有配置验证命令时，程序不会独立确认测试退出码。模型的判断仍可能出错，请在合并或部署前检查改动。

![模拟会话的返工意见与验收清单](docs/conversation.png)

## 长时间运行

- 每批默认 12 轮，每次最多 8 小时，CLI 无输出 45 分钟暂停。运行设置允许调整至 24 轮、24 小时和 240 分钟。可要求在计划生成后暂停。
- 连续三轮卡在同组验收项或同一测试退出码时暂停。格式异常会重试一次。遇到明确阻塞、权限或配额问题时可查看记录再继续。
- 可中途发送补充，旧目标的结论不能结束新任务。暂停会停止本轮进程，保留已经写入的项目文件。退出后重新打开，选中记录点「继续协作」。
- 运行时保持程序开启、电脑唤醒和网络可用。程序不提供开机自启、自动回滚或后台服务。会话可导出 Markdown。

## 权限、费用与存档

**公开版默认关闭 Antigravity 全部工具自动批准。** 默认的 `accept-edits` 模式仍允许修改文件，部分命令可能被 CLI 拒绝。启用全部批准将跳过工具提示，进程拥有当前 Windows 用户权限，操作范围可超出项目目录。建议使用独立工作副本。每次启动真实协作前会集中确认一次。

本地验证直接执行你指定的 Windows PowerShell 5.1 命令，即使关闭工具自动批准也会执行。项目脚本可能被实施阶段改写。请检查脚本，避免在命令中填写凭据。失败应明确返回非零退出码。

CLI 沿用本机登录、模型和计费配置。任务、必要的项目内容和测试输出可能发送给模型服务。公开版在 `%LOCALAPPDATA%\CYANHEM` 保存明文设置、会话和备份。分享记录前请检查敏感内容。

## 从源码构建

在 Windows x64 上使用 PowerShell 7.4 或更新版本，依赖系统 .NET Framework 4.8 和 PowerShell 自带的 Roslyn。

```powershell
.\test.ps1
.\build.ps1
.\CYANHEM.exe
```

默认测试使用模拟 CLI、本地测试子进程和 WPF 界面，不调用在线模型。`-LiveSmoke` 仅用于主动选择的真实联调，会消耗额度，并在新测试目录中给予 Antigravity 全部工具权限。

仅供受信任的自用环境，可执行 `.\build.ps1 -Name CYANHEM-Personal -Personal`。此版本默认启用全部工具自动批准，使用独立的 `%LOCALAPPDATA%\CYANHEM-Personal` 存档。两种构建均可在设置中调整权限。

CYANHEM 是独立开源项目，与 OpenAI 和 Google 无官方隶属关系。第三方 CLI 与在线服务各自遵循其许可和使用条款。
