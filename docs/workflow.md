# 工作流设计与参考项目

一个阶段只让一方修改工作副本，另一方以只读视角独立核验。结合交叉评议、人工审批、专项复核与独立终审，每一轮都能明确回答四个问题：方向和分工用户确认了吗？目标还有哪些没达成？本地验证实际通过了吗？下一轮应修复什么？

## 参考项目和取舍

| GitHub 项目 | 参考思路 | CYANHEM 的选择 |
| --- | --- | --- |
| [PolyArch/humanize](https://github.com/PolyArch/humanize) | 执行与审阅循环、分阶段复核 | 将逐项复审、专项复核与最终终审拆成独立只读调用 |
| [Xiaofuziod/agentpipe](https://github.com/Xiaofuziod/agentpipe) | 用真实命令检查结果 | 用户指定的测试失败就退回，不允许文字结论覆盖非零退出码 |
| [ghbaud/codex-review-loop](https://github.com/ghbaud/codex-review-loop) | 跟踪审阅意见 | 编号清单贯穿同一目标版本，逐项保留最近一次证据 |
| [snarktank/ralph](https://github.com/snarktank/ralph) | 刷新上下文并保留交接信息 | 通过本地会话存档交接目标、计划和最近报告 |
| [promptadvisers/claudex](https://github.com/promptadvisers/claudex) | 引入不同审阅角度 | 支持功能、架构、测试、界面、回归专项复核，终审屏蔽历史报告与结论 |
| [keli-wen/cospan](https://github.com/keli-wen/cospan) | 利用已有 CLI 工作环境 | 保留各自的安装、登录、模型配置和计费 |
| [steveyegge/beads](https://github.com/steveyegge/beads) | 依赖顺序与里程碑进度 | 按 M1–M6 里程碑分组推进，全局否决回退至最早受影响里程碑 |
| [thedotmack/claude-mem](https://github.com/thedotmack/claude-mem) / [mem0ai/mem0](https://github.com/mem0ai/mem0) | 跨会话记忆与相关性/时间排序 | 同项目已完成会话按关键词重合度与时间检索最多 3 条摘要，仅规划阶段注入 |

这些项目提供流程设计参考，运行时不需要安装它们。

## v0.4.0 交接协议示例（跨平台 CLI + 可选 Windows 桌面版）

主持方（A，默认 Codex，可自由选择 Codex / Antigravity / DeepSeek API）生成里程碑与验收清单：

```text
PLAN
AC1 | M1 | CODEX | 筛选规则与排序逻辑 | 切换筛选时保留原始顺序
AC2 | M2 | AGY | 界面交互与空状态 | 没有匹配项时显示空状态与一键重置
STEPS
M1: 新增状态筛选纯函数与单元测试。
M2: 接入界面筛选条、空状态提示、重置按钮及渲染截图核验。
```

另一端以独立技术顾问身份只读评议（最多一轮异议与裁决）：

```text
CHANGE
建议在 M1 覆盖空集合边界，在 M2 补充空状态的一键重置与截图验证。
```

裁决完成后进入「人工审阅」。用户可批准实施，或填写修改意见退回重新规划；等待期间停表且不发起模型调用。

实施通过本地验证（若已配置）后，由实施方的另一端只读复审，且不传入执行报告：

```text
REVISE
AC2 | FIX | 查看渲染截图发现空状态缺少一键重置按钮，请补齐并重拍截图验证
```

- 缺号、重复、无证据或结论冲突会触发格式重试（最多自动重试一次）。
- 所有审阅阶段（里程碑复审、专项复核、独立终审）均要求：涉及界面或视觉验收项时，只有实际查看了渲染截图或界面画面才能判 `OK`，仅看源码不得声称视觉验证通过。
- 若单一实施方完成了全部里程碑（或关闭动态分工），专项复核不会轮换到实施方自审。
- 专项复核或独立终审若发现缺陷，会自动回退至最早受影响的里程碑，并重置后续里程碑状态重新验证。

## 中断、预算、记忆与检查点

- 进度在阶段切换及运行期间定期以临时文件原子替换落盘，并保留 `.bak` 备份。执行中断后恢复时，优先运行本地验证或由另一端先核查现有改动。
- 单次时限（分钟）、每批轮数、CLI/验证静默超时与总调用次数预算各自独立生效。检测到 429 / 限流 / 额度不足时安全暂停，并提示恢复后从当前检查点继续。
- Git 检查点借助临时 `GIT_INDEX_FILE` 生成树对象并写入 `refs/cyanhem/<sessionId>/<hash>`，不修改真实暂存区，遵循 `.gitignore` 规则，恢复时写入独立隔离目录（CLI 默认位于 `<CYANHEM_HOME>/restored/<id>`，Windows 桌面版位于 `%LOCALAPPDATA%\CYANHEM-Restored\<guid>`），不覆盖原项目文件。
