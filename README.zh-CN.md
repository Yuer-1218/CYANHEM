<div align="center">

# CYANHEM

<p><a href="README.md">English</a> &nbsp;|&nbsp; <strong>简体中文</strong></p>

**自由选择 A 指导 B（Codex / Antigravity / DeepSeek API）**<br/>
Windows 多模型协作桌面工具：规划评议、人工审批、分阶段实施、本地验证、交叉复审与独立终审。<br/>
<sub><em>软件默认英文界面，支持在左侧栏或设置中一键实时切换为简体中文（无需重启）。</em></sub>

<p>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-161E26?style=flat-square&logo=windows&logoColor=78E7E0" alt="Windows 10/11"/>
  <img src="https://img.shields.io/badge/Runtime-.NET%20Framework%204.8-161E26?style=flat-square&labelColor=161E26&color=2C626C" alt=".NET Framework 4.8"/>
  <img src="https://img.shields.io/badge/UI-English%20%2F%20%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-4DC9DE?style=flat-square&labelColor=161E26" alt="中英双语界面"/>
  <img src="https://img.shields.io/badge/Version-v0.3.0-4DC9DE?style=flat-square&labelColor=161E26" alt="v0.3.0"/>
  <img src="https://img.shields.io/badge/Offline%20Checks-191%20Passed-3FA89A?style=flat-square&labelColor=161E26" alt="191 项离线检查通过"/>
  <img src="https://img.shields.io/badge/License-MIT-75B9FE?style=flat-square&labelColor=161E26" alt="MIT License"/>
</p>

<p>
  <a href="https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe"><strong>下载 Windows 单文件 EXE</strong></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Yuer-1218/CYANHEM/releases">发布记录</a>
  &nbsp;·&nbsp;
  <a href="docs/workflow.md">工作流设计与参考项目</a>
  &nbsp;·&nbsp;
  <a href="#从源码构建">从源码构建</a>
  &nbsp;·&nbsp;
  <a href="LICENSE">MIT 许可</a>
</p>

<br/>

<img src="docs/welcome-zh.png" alt="CYANHEM 简体中文界面与 A 指导 B 模型选择器" width="96%"/>

</div>

---

## 为什么做 CYANHEM

单个 AI 会话长时间改代码，容易出现**自己定方案、自己实现、自己宣布通过**的盲区。CYANHEM 把协作拆成明确分工与独立核验：

| 特性 | 说明 |
| :--- | :--- |
| **A 指导 B 自由组合** | 从 **Codex CLI**、**Antigravity CLI**、**DeepSeek API** 中任选指导方 (A) 与执行方 (B)，支持一键 `指导 ⇄` 互换，以及可选的 CLI `--model` 指定。 |
| **中英双语实时切换** | 软件默认采用英文界面，点击左下角 **`中文 / EN`** 或在设置中选择语言即可立即切换为简体中文，无需重启，中英文历史存档互通。 |
| **DeepSeek API 原生集成** | 支持 `deepseek-reasoner`（多轮工具调用完整保留 `reasoning_content`）与 `deepseek-chat`；API Key 经 Windows DPAPI 加密存本机，提供零 Token `/models` 连接测试与工作区沙盒文件工具。 |
| **先评议、再审批、后改代码** | A 生成里程碑计划与分工理由，B 只读评议（`AGREE` / `CHANGE`），随后默认暂停在「人工审阅」由你拍板；待审阅期间停表且零模型调用。 |
| **动态里程碑与交叉复审** | 支持固定分工（A 指导复审、B 实施）或动态分工（A/B 按里程碑轮换实施）；每次复审自动屏蔽执行报告，并强制要求视觉验收项必须实际查看渲染截图。 |
| **真测试、专项复核与独立终审** | 配置本地验证命令后，非零退出码直接触发返工；支持功能 / 架构 / 测试 / 界面 / 回归专项复核与全新会话独立终审，否决自动回退至首个受影响里程碑。 |
| **项目记忆与无侵入检查点** | 同目录已完成会话摘要仅在规划阶段按相关性与时间注入；可选本地 Git 检查点借用临时索引生成快照，不修改真实暂存区，恢复仅写入独立副本目录。 |

---

## 一次协作如何流转

```mermaid
flowchart LR
    A["01 规划<br/>指导方 A · 只读"] --> B["02 方案评议<br/>执行方 B · 只读"]
    B -->|CHANGE 异议裁决| A
    B -->|AGREE| C{"03 人工审阅<br/>你 · 停表等待"}
    C -->|退回修改| A
    C -->|批准并实施| D["04 分阶段实施<br/>M1..M6"]
    D --> E["05 本地验证<br/>可选 PowerShell"]
    E -->|退出码非 0| D
    E -->|通过| F["06 交叉复审<br/>另一端只读 · 屏蔽报告"]
    F -->|REVISE| D
    F -->|下一里程碑| D
    F -->|全部通过| G["07 专项复核<br/>功能/架构/测试/界面/回归"]
    G -->|否决回退| D
    G -->|通过| H["08 独立终审<br/>全新只读会话"]
    H -->|否决回退| D
    H -->|PASS| I(["完成交付"])
```

| 阶段 | 执行角色 | 通过条件 |
| :--- | :--- | :--- |
| **规划** | 指导方 (A) 只读 | 拆分为 1–6 个里程碑、1–12 条连续编号验收项，附分工理由与步骤 |
| **方案评议** | 执行方 (B) 只读 | 输出 `AGREE` 或 `CHANGE` 并给出依据与替代方案（最多一轮裁决） |
| **人工审阅**（默认开启） | 你 | 核对右侧里程碑树后点击「批准并实施」，或填写意见「退回修改」 |
| **分阶段实施** | 固定由 B 实施；动态模式按里程碑轮换 A / B | 仅完成当前里程碑对应项并交接路径、测试与画面证据 |
| **本地验证**（可选） | Windows PowerShell 5.1 | 用户指定命令退出码为 `0`，非零直接退回实施 |
| **交叉复审** | 当前实施方的另一端（只读） | 隔离执行报告，逐项给证据；缺号、重复或结论矛盾触发格式重试 |
| **专项复核**（可选） | 另一端只读（单实施方绝不自审） | 按选定维度核对全局清单；界面项须实际查看渲染截图才可判通过 |
| **独立终审**（默认开启） | 全新只读会话 | 隔离先前报告与审阅结论重核项目实物；发现缺陷自动回到最早受影响里程碑 |

---

## 界面预览

### 计划与分工人工审阅（英文默认界面）
规划与评议完成后自动暂停并停表，在右侧直观展示里程碑树、分工理由与待核验条目，未批准前不会修改任何项目文件。

<img src="docs/approval.png" alt="CYANHEM 人工审阅界面与里程碑任务树" width="96%"/>

### 专项否决返工与独立终审
支持完整过程追溯、逐项验收证据与调用/返工/耗时统计，并可一键导出 Markdown 协作报告。

<img src="docs/conversation.png" alt="CYANHEM 专项返工与独立终审界面" width="96%"/>

<details>
<summary><strong>展开查看更多界面：运行设置（语言 / DeepSeek API / 预算）与项目记忆 / Git 检查点</strong></summary>

<br/>

**运行设置：语言切换、自动化边界、模型指定与 DeepSeek API 配置**

<img src="docs/settings.png" alt="CYANHEM 运行设置与 DeepSeek API 配置" width="66%"/>

<br/>

**项目记忆与本地 Git 检查点恢复**

<img src="docs/memory.png" alt="CYANHEM 项目记忆与 Git 检查点窗口" width="68%"/>

</details>

---

## 快速开始

1. **运行程序**：下载单文件 [`CYANHEM.exe`](https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe)（Windows 10 / 11，依赖系统自带 .NET Framework 4.8，未签名；可在[发布页](https://github.com/Yuer-1218/CYANHEM/releases)核对 SHA-256，或自行从源码构建）。软件默认英文界面，点击左下角 **`中文 / EN`** 即可立即切换为简体中文。
2. **先点「本地演示」**：在首页选择你感兴趣的 **指导方 (A) → 执行方 (B)** 组合，点击左下角「本地演示 / Local Demo」，无需登录、不消耗额度，约十余秒即可完整体验规划评议、人工审阅停表、换人实施、专项界面否决返工与独立终审。
3. **准备模型接入**（只检查本次所选组合需要的服务）：
   - **Codex CLI**：安装 [Codex CLI](https://developers.openai.com/codex/cli/)，在终端确认 `codex login status` 已登录。
   - **Antigravity CLI**：安装 [Antigravity CLI](https://antigravity.google/)，在终端确认 `agy login --status` 已登录。
   - **DeepSeek API**：打开左下角「运行设置 / Settings」，填写 DeepSeek API Key（自动使用 Windows DPAPI 加密保存于本机）或设置系统环境变量 `DEEPSEEK_API_KEY`，点「测试连接 / Test」验证（调用 `/models`，不消耗 Token）。
4. **发起协作**：选择一个有备份的项目目录，写清目标、约束与验收标准，按需填写测试命令（如 `npm.cmd test`）和单次时限，创建会话后点击「开始协作 / Start」。

> **试试这个任务示例**  
> 给任务列表增加「全部 / 已完成 / 未完成」三种筛选。保留现有排序和存储格式。没有匹配项时显示空状态文案和一键重置按钮。补充筛选与重置测试，验证刷新后原有数据仍能正常加载。

---

## 长时间运行、预算与异常恢复

- **四重独立边界**：每批执行轮数（1–24 轮，默认 12）、单次运行时限（1–1440 分钟，默认 480）、CLI/验证静默超时（5–240 分钟，默认 45）与可选「总调用次数预算」（0–500 次，默认不限）各自独立生效；等待人工审阅期间自动停表。
- **防死循环与额度保护**：连续三轮卡在同组验收项或同一测试退出码自动暂停；格式异常自动重试一次；检测到 HTTP `402`（余额不足）、`429`（速率/额度限制）或权限拦截时安全暂停并保留现场，恢复后点「继续协作」即可从当前检查点续跑。
- **原子落盘与中途改需求**：进度定期通过临时文件原子替换写入并保留 `.bak` 备份；运行中可随时发送补充要求或更换项目目录，旧计划与旧批准自动失效并重新规划。

---

## 项目记忆与 Git 检查点

- **项目记忆（默认开启，可随时关闭）**：仅在规划阶段从同一项目目录、允许记忆的已完成会话中按关键词重合度和时间检索最多 3 条摘要（附 `yyyy-MM-dd HH:mm` 时间戳与冲突处理提示），包含历史决策、交接与返工问题。审阅、专项复核与独立终审均不注入历史记忆。
- **本地 Git 检查点（可选，默认关闭）**：在首次实施前和每个里程碑通过后，使用独立临时 `GIT_INDEX_FILE` 将快照写入本地 `refs/cyanhem/<sessionId>/<tree>`，不改动你的 Git 暂存区，也不会包含 `.gitignore` 忽略的文件。恢复时输出到 `%LOCALAPPDATA%\CYANHEM-Restored\<id>` 独立目录，不覆盖原项目。
- **隐私提示**：Git 检查点会保存已跟踪文件及所有**未被 `.gitignore` 忽略**的新文件；启用前请确认目录中没有未加入 `.gitignore` 的密钥或隐私文件。

---

## 权限、安全与存档隔离

- **公开版默认保守权限**：`CYANHEM.exe` 默认关闭 Antigravity 全工具自动批准（采用 `accept-edits` 模式）；Codex 实施使用 `workspace-write` 沙盒；DeepSeek API 仅提供严格限制在工作目录内的文件工具（禁止 `..` 越界与 `.git` 修改），只读阶段不暴露任何写入工具。
- **高权限提醒**：若手动开启 Antigravity 全工具自动批准，CLI 将跳过权限提示并在当前 Windows 用户权限下执行命令（操作范围不限于所选项目目录），仅建议在受信任任务与独立副本中启用。本地验证命令始终按当前用户权限在 PowerShell 5.1 中执行。
- **本机存档**：公开版在 `%LOCALAPPDATA%\CYANHEM` 保存设置与会话记录（DeepSeek API Key 使用 Windows DPAPI 加密存储，其余会话内容为本地明文 JSON，分享导出的 Markdown 前请自查敏感信息）；自用版独立存档于 `%LOCALAPPDATA%\CYANHEM-Personal`。

---

## 从源码构建

零外部 NuGet 依赖。在 Windows x64 上使用 **PowerShell 7.4+**，直接调用系统自带 .NET Framework 4.8 与 PowerShell 内置 Roslyn 编译器即可构建：

```powershell
# 运行全部 191 项离线测试（模拟 CLI / 本地回环模拟 DeepSeek HTTP / 临时 Git / 中英双语 WPF 界面）
.\test.ps1

# 构建公开版单文件 EXE（默认关闭 Antigravity 全工具自动批准）
.\build.ps1
.\CYANHEM.exe
```

- `-LiveSmoke` 仅用于主动选择的真实在线联调，不会包含在默认 `.\test.ps1` 中。
- 仅供受信任自用环境构建自用版（默认开启 Antigravity 全工具自动批准并使用独立存档目录）：

```powershell
.\build.ps1 -Name CYANHEM-Personal -Personal
```

---

<div align="center">
  <sub>CYANHEM 是独立开源项目（MIT License），与 OpenAI、Google 及 DeepSeek 无官方隶属关系。各第三方 CLI 与 API 服务遵循其各自许可与计费条款。</sub>
</div>
