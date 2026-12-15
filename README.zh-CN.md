<div align="center">

# CYANHEM

<p><a href="README.md">English</a> &nbsp;|&nbsp; <strong>简体中文</strong></p>

**跨平台、零依赖的多模型协作开发 CLI（自选 A 指导 B）**<br/>
自由组合 **Codex CLI**、**Antigravity CLI** 与 **DeepSeek API** 作为指导方（A）与实施方（B），串联规划、交叉评议、人工审批、里程碑实施、本地真实命令验证、隔离复审与独立终审。<br/>
<sub><em>零外部 npm 依赖 · 原生支持 Linux / macOS / Windows · 默认英文界面，支持 <code>--lang zh</code> 切换简体中文</em></sub>

<p>
  <a href="https://github.com/Yuer-1218/CYANHEM/actions/workflows/ci.yml">
    <img src="https://github.com/Yuer-1218/CYANHEM/actions/workflows/ci.yml/badge.svg" alt="CI 状态"/>
  </a>
  <img src="https://img.shields.io/badge/Platform-Linux%20%7C%20macOS%20%7C%20Windows-161E26?style=flat-square&color=2C626C" alt="Linux | macOS | Windows"/>
  <img src="https://img.shields.io/badge/Runtime-Node.js%20%E2%89%A5%2018%20%C2%B7%20%E9%9B%B6%E4%BE%9D%E8%B5%96-161E26?style=flat-square&color=3FA89A" alt="Node.js >= 18 · 零依赖"/>
  <img src="https://img.shields.io/badge/Version-v0.4.0-4DC9DE?style=flat-square&labelColor=161E26" alt="v0.4.0"/>
  <img src="https://img.shields.io/badge/%E8%AF%AD%E8%A8%80-English%20%2F%20%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-4DC9DE?style=flat-square&labelColor=161E26" alt="中英双语"/>
  <img src="https://img.shields.io/badge/License-MIT-75B9FE?style=flat-square&labelColor=161E26" alt="MIT 许可"/>
</p>

<p>
  <a href="#快速上手"><strong>快速上手（CLI）</strong></a>
  &nbsp;·&nbsp;
  <a href="#常用命令">命令参考</a>
  &nbsp;·&nbsp;
  <a href="docs/workflow.md">工作流设计</a>
  &nbsp;·&nbsp;
  <a href="#可选windows-桌面版">Windows 桌面版（可选）</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Yuer-1218/CYANHEM/releases">版本发布</a>
</p>

</div>

---

## 快速上手

在 **Linux / macOS / Windows** 上仅需 **Node.js 18+**，无需下载任何第三方 npm 依赖包。

### 1. 先跑离线演示（免登录、零联网、不改本地文件）

```bash
# 直接通过 npx 体验
npx github:Yuer-1218/CYANHEM demo --lang zh

# 或全局安装
npm install -g github:Yuer-1218/CYANHEM
cyanhem config set lang zh
cyanhem demo

# 体验 DeepSeek 指导 Antigravity
cyanhem demo -a DeepSeek -b Antigravity --lang zh
```

```text
CYANHEM  v0.4.0 · 本地演示（Codex 指导 Antigravity）
────────────────────────────────────────────────────────────────────
01 规划        Codex         2 个里程碑（M1..M2），2 条验收项
02 交叉评议    Antigravity   CHANGE → 建议补充空状态一键重置与截图验证
01 裁决        Codex         已采纳并更新 M2 验收项

════════════════════════════════════════════════════════════════════
人工审批关口  ·  暂停计时 · 零模型调用
────────────────────────────────────────────────────────────────────
M1   Codex · 筛选规则与排序逻辑
    ○ AC1   切换筛选时保留原始顺序
M2   Antigravity · 界面交互与空状态
    ○ AC2   无匹配时显示空状态与一键重置按钮
════════════════════════════════════════════════════════════════════
[A]批准实施 / [R]退回修改 / [Q]退出暂停: a
```

### 2. 检查环境并接入你选择的模型

运行前预检**只检查本次选中的 A / B 两个模型**，未选中的模型无需登录或配置：

```bash
cyanhem doctor
```

- **Codex CLI**：安装 [Codex CLI](https://developers.openai.com/codex/cli/) 并执行 `codex login`。
- **Antigravity CLI**：安装 [Antigravity CLI](https://antigravity.google/) 并执行 `agy login`。
- **DeepSeek API**：设置环境变量 `DEEPSEEK_API_KEY`，或写入本地配置（Linux/macOS 自动设为 `0600` 权限）：

```bash
cyanhem config set deepseek-key sk-...
cyanhem config test-deepseek          # 仅调用 GET /models，零 Token 消耗
```

### 3. 启动真实 A 指导 B 协作

```bash
# 默认：Codex 指导 Antigravity，并在每个里程碑后执行真实测试命令
cyanhem run "给任务列表增加全部/已完成/未完成筛选，并补齐空状态一键重置与单测" \
  -d ./my-project \
  -v "npm test"

# DeepSeek 指导 Codex，启用专项复核、调用上限和 Git 检查点
cyanhem run "重构认证中间件并补全回归测试" \
  -a DeepSeek -b Codex \
  -d ./my-project \
  -v "npm test" \
  --lenses Func,Arch,Test \
  --budget 24 \
  --checkpoint
```

---

## 核心特性

单模型长程开发最容易陷入**“自己规划、自己修改、自己宣布通过”**的盲区。CYANHEM 把方向制定、代码实施、真实验证与独立复核拆分到你自选的两个模型协作闭环中：

| 特性 | 说明 |
| :--- | :--- |
| **自选 A 指导 B 模型组合** | 可从 **Codex CLI**、**Antigravity CLI**、**DeepSeek API** 中任选指导方（A）与实施方（B），并支持分别自定义模型名（`codex-model`、`agy-model`、`deepseek-model`）。 |
| **跨平台零依赖 CLI** | 纯 Node.js ESM（≥ 18），零第三方包依赖。原生运行于 Linux、macOS、Windows 终端、SSH、tmux 与容器；支持 `NO_COLOR`、非交互终端安全暂停与 `Ctrl+C` 优雅落盘。 |
| **原生 DeepSeek API 接入** | 支持 `deepseek-reasoner`（多轮工具调用完整保留 `reasoning_content`）与 `deepseek-chat`；文件工具严格限定在项目工作区内（拦截 `..`、符号链接逃逸与 `.git` 写入），并支持不支持工具端点时的只读快照回退。 |
| **先评议、经人工审批再改代码** | 指导方 A 拆分里程碑（M1–M6）与验收项（AC1–AC12），实施方 B 只读评议（`AGREE` / `CHANGE`），默认停在**人工审批关口**——等待期间自动停表、零模型调用。 |
| **动态里程碑与隔离交叉复审** | 支持固定分工（A 指导复审，B 实施）或动态轮换（A / B 按里程碑交替实施并交叉复审）；复审默认屏蔽实施汇报原文，界面/视觉类验收项必须查看实际渲染截图才可判 `OK`。 |
| **真实本地验证与独立终审** | Linux/macOS 通过 `/bin/sh -c`、Windows 通过 PowerShell 执行你的真实测试命令，非零退出码立即打回返工；全部完成后由专项复核（功能/架构/测试/界面/回归）与全新会话**独立终审**把关，否决自动回退至最早受影响里程碑。 |
| **项目记忆与无侵入 Git 检查点** | 同目录已完成会话摘要仅在规划阶段按关键词与时间召回（绝不注入复审/终审）；可选 Git 检查点通过独立临时 `GIT_INDEX_FILE` 写入 `refs/cyanhem/<id>/<tree>`，完全不污染真实暂存区。 |
| **中英双语与存档互通** | 默认英文输出，可随时通过 `--lang zh` 或 `cyanhem config set lang zh` 切换简体中文，中英文会话存档完全兼容。 |

---

## 协作流转机制

```mermaid
flowchart LR
    A["01 规划<br/>指导方 A · 只读"] --> B["02 交叉评议<br/>实施方 B · 只读"]
    B -->|CHANGE 裁决| A
    B -->|AGREE| C{"03 人工审批<br/>你 · 停表等待"}
    C -->|退回修改| A
    C -->|批准实施| D["04 里程碑实施<br/>M1..M6"]
    D --> E["05 本地验证<br/>/bin/sh 或 PowerShell"]
    E -->|非零退出码| D
    E -->|退出码 0| F["06 隔离交叉复审<br/>另一方 · 屏蔽汇报"]
    F -->|REVISE 返工| D
    F -->|下一里程碑| D
    F -->|全部里程碑通过| G["07 专项复核<br/>功能/架构/测试/界面/回归"]
    G -->|否决回退| D
    G -->|PASS| H["08 独立终审<br/>全新只读会话"]
    H -->|否决回退| D
    H -->|PASS| I(["完成"])
```

| 阶段 | 执行方 | 通过条件 |
| :--- | :--- | :--- |
| **规划** | 指导方（A），只读 | 拆分 1–6 个里程碑与 1–12 条编号验收项，并写明依据与步骤 |
| **交叉评议** | 实施方（B），只读 | 输出 `AGREE` 或 `CHANGE`（带具体证据与替代方案，最多一轮裁决） |
| **人工审批** *(默认开启)* | 你 | 检查里程碑树，输入 `[A]` 批准实施、`[R]` 退回重规划或 `[Q]` 暂停退出 |
| **里程碑实施** | 固定：B · 动态：按里程碑由 A 或 B 实施 | 仅完成当前里程碑验收项，汇报改动文件、测试结果与视觉证据 |
| **本地验证** *(可选)* | `/bin/sh -c` 或 PowerShell | 用户指定的真实测试命令返回退出码 `0`，非零退出立即触发返工 |
| **交叉复审** | 实施方的另一端，只读 | 不传入执行报告原文；每条验收项均需明确 `OK`/`FIX` 证据与严格格式校验 |
| **专项复核** *(可选)* | 另一方只读 *(禁止自审)* | 按所选视角核查全部验收项；界面/视觉项必须查看渲染截图 |
| **独立终审** *(默认开启)* | 全新只读会话 | 屏蔽历史报告与结论重新核验工作区；发现缺陷自动回退至最早受影响里程碑 |

---

## 常用命令

| 命令 | 说明 |
| :--- | :--- |
| `cyanhem demo [选项]` | 运行免登录、零联网的本地完整流程演示（支持 `-a`、`-b`、`--auto-approve`、`--lang zh`） |
| `cyanhem run "<目标>" [选项]` | 创建并启动一次 A 指导 B 协作会话（别名：`start`） |
| `cyanhem resume <id> [选项]` | 从暂停、中断或待审批状态继续会话（支持唯一 ID 前缀） |
| `cyanhem note <id> "<说明>"` | 追加补充需求（自动失效旧规划/审批并触发重规划） |
| `cyanhem list` | 查看历史会话列表、状态、模型组合、调用与返工统计 |
| `cyanhem show <id>` | 查看会话的里程碑树、验收清单与最近记录 |
| `cyanhem export <id> [-o 文件]` | 导出完整 Markdown 审阅报告 |
| `cyanhem checkpoints <id>` | 查看本地 Git 检查点（`--restore <hash>` 恢复到隔离目录） |
| `cyanhem config get \| set \| test-deepseek` | 查看或配置默认语言、各模型覆盖名、预算限制及测试 DeepSeek `/models` |
| `cyanhem doctor` | 检测 Node 版本、`codex`、`agy`、`git` 与 DeepSeek 配置状态 |

<details>
<summary><strong><code>cyanhem run</code> / <code>cyanhem resume</code> 常用参数</strong></summary>

| 参数 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `-d, --dir <路径>` | 当前目录 | 目标项目目录 |
| `-a, --primary <模型>` | `Codex` | 指导方（`Codex` / `Antigravity` / `DeepSeek`） |
| `-b, --secondary <模型>` | `Antigravity` | 实施方（`Codex` / `Antigravity` / `DeepSeek`） |
| `--dynamic` / `--fixed` | `--dynamic` | 动态轮换里程碑分工，或固定由 A 指导复审、B 实施 |
| `-v, --verify <命令>` | *(无)* | 每次实施后执行的本地验证命令 |
| `--lenses <视角>` | `Func,Test` | 专项复核视角（`Func,Arch,Test,UI,Reg`） |
| `--no-approval` | 关闭 | 跳过交互式人工审批关口 |
| `--no-audit` | 关闭 | 跳过独立终审 |
| `--no-memory` | 关闭 | 规划阶段不召回同目录项目记忆 |
| `--checkpoint` | 关闭 | 在首次实施前与每个通过里程碑后创建无侵入 Git 检查点 |
| `--rounds <n>` | `12` | 单批最大轮数（`1–24`） |
| `--budget <n>` | `0`（不限） | 会话总调用预算上限（`0–500`） |
| `--duration <分钟>` | `480` | 单次最长持续时长（`1–1440` 分钟） |
| `--timeout <分钟>` | `45` | CLI / 验证命令静默超时（`5–240` 分钟） |
| `--approve-tools` | 关闭 | 在实施阶段为 Antigravity 开启 `--dangerously-skip-permissions`（谨慎使用） |
| `-y, --yes` | 关闭 | 跳过运行前的写入权限确认提示 |
| `--lang <en\|zh>` | 配置项（默认 `en`） | 临时指定本次命令的输出语言 |

</details>

---

## 边界控制、安全与本地存储

- **四重独立边界**：单批轮数（`1–24`）、单次运行时长（`1–1440` 分钟）、子进程静默超时（`5–240` 分钟）与可选总调用预算（`0–500`）。人工审批期间自动停表。
- **防卡死与限流恢复**：连续 3 轮卡在同一验收项或退出码时自动暂停；协议格式异常自动重试一次；自动识别 HTTP `402`（余额不足）、`429`（限流/配额耗尽）与权限拦截，安全落盘后可随时 `cyanhem resume <id>` 续跑。
- **保守安全默认值**：
  - Antigravity 默认使用 `accept-edits` 模式，不开启全自动工具授权（`--approve-tools` 默认关闭）。
  - Codex 在实施阶段使用 `--sandbox workspace-write`，规划/复审阶段使用 `--sandbox read-only`。
  - DeepSeek API 工具严格限制在项目目录内（拦截 `..` 路径穿越、符号链接越界与 `.git` 写入），只读阶段完全不暴露写工具。
  - 本地验证命令以当前系统用户身份运行；非信任项目建议在隔离工作副本或容器中执行。
- **跨平台本地数据目录**：
  - **Linux / macOS**：`$XDG_CONFIG_HOME/cyanhem`（默认 `~/.config/cyanhem`），`settings.json` 自动限制为 `0600` 权限。
  - **Windows**：`%LOCALAPPDATA%\CYANHEM-CLI`。
  - 可通过环境变量 `CYANHEM_HOME` 自定义存储路径。
  - 会话状态采用 `.tmp` 原子替换 + `.bak` 自动恢复，日志自动脱敏 API 密钥与 Token。
  - **Git 检查点隐私提示**：检查点会记录已跟踪文件及所有未被 `.gitignore` 忽略的新文件，开启前请确认敏感文件已被忽略。

---

## 可选：Windows 桌面版

如果你更习惯图形界面，原零依赖 **Windows WPF 桌面版**保留在 [`desktop-win/`](desktop-win/) 目录下，并继续在 [Releases](https://github.com/Yuer-1218/CYANHEM/releases) 提供单文件构建：

- 直接下载 [`CYANHEM.exe`](https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe)（Windows 10/11，系统自带 .NET Framework 4.8，默认英文并支持侧边栏一键 `中文 / EN` 切换，DeepSeek Key 使用 Windows DPAPI 加密）。
- 或在 `desktop-win/` 目录使用 PowerShell 7.4+ 从源码构建：

```powershell
cd desktop-win
.\test.ps1    # 运行 191 项桌面版离线测试
.\build.ps1   # 编译单文件 CYANHEM.exe
```

<details>
<summary><strong>展开查看 Windows 桌面版界面截图</strong></summary>

<br/>

<img src="docs/welcome.png" alt="CYANHEM Windows 桌面版欢迎页" width="92%"/>

<br/><br/>

<img src="docs/approval.png" alt="CYANHEM Windows 桌面版人工审批与里程碑树" width="92%"/>

<br/><br/>

<img src="docs/conversation.png" alt="CYANHEM Windows 桌面版返工与终审记录" width="92%"/>

<br/><br/>

<img src="docs/settings.png" alt="CYANHEM Windows 桌面版设置面板" width="66%"/>

<br/><br/>

<img src="docs/memory.png" alt="CYANHEM Windows 桌面版项目记忆与检查点" width="68%"/>

<br/><br/>

<img src="docs/welcome-zh.png" alt="CYANHEM Windows 桌面版简体中文界面" width="88%"/>

</details>

---

## 本地开发与测试

```bash
git clone https://github.com/Yuer-1218/CYANHEM.git
cd CYANHEM

# 运行全量跨平台离线测试（Node 内置 node:test，零依赖）
npm test

# 直接运行本地 CLI
node bin/cyanhem.mjs demo --auto-approve --lang zh
```

GitHub Actions 会在每次提交时自动在 **Ubuntu（Node 18 / 20 / 22）**、**macOS（Node 20）** 与 **Windows（Node 20 + desktop-win 离线测试）** 上执行验证。

---

<div align="center">
  <sub>CYANHEM 为独立开源项目（MIT License），与 OpenAI、Google、DeepSeek 无官方关联。第三方 CLI 与 API 服务遵循其各自的许可与计费条款。</sub>
</div>
