<div align="center">

# CYANHEM

<p><strong>English</strong> &nbsp;|&nbsp; <a href="README.zh-CN.md">简体中文</a></p>

**Pick any A-guides-B pair (Codex / Antigravity / DeepSeek API)**<br/>
A Windows desktop multi-model collaboration studio for planning, peer challenge, human approval, milestone execution, local verification, cross-review, and independent final audit.<br/>
<sub><em>English UI by default with one-click live switch to 简体中文.</em></sub>

<p>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-161E26?style=flat-square&logo=windows&logoColor=78E7E0" alt="Windows 10/11"/>
  <img src="https://img.shields.io/badge/Runtime-.NET%20Framework%204.8-161E26?style=flat-square&labelColor=161E26&color=2C626C" alt=".NET Framework 4.8"/>
  <img src="https://img.shields.io/badge/UI-English%20%2F%20%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-4DC9DE?style=flat-square&labelColor=161E26" alt="Bilingual UI"/>
  <img src="https://img.shields.io/badge/Version-v0.3.0-4DC9DE?style=flat-square&labelColor=161E26" alt="v0.3.0"/>
  <img src="https://img.shields.io/badge/Offline%20Checks-191%20Passed-3FA89A?style=flat-square&labelColor=161E26" alt="191 Offline Checks"/>
  <img src="https://img.shields.io/badge/License-MIT-75B9FE?style=flat-square&labelColor=161E26" alt="MIT License"/>
</p>

<p>
  <a href="https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe"><strong>Download Windows Single-File EXE</strong></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Yuer-1218/CYANHEM/releases">Releases</a>
  &nbsp;·&nbsp;
  <a href="docs/workflow.md">Workflow Design</a>
  &nbsp;·&nbsp;
  <a href="#build-from-source">Build from Source</a>
  &nbsp;·&nbsp;
  <a href="LICENSE">MIT License</a>
</p>

<br/>

<img src="docs/welcome.png" alt="CYANHEM welcome screen with selectable A-guides-B model pair" width="96%"/>

</div>

---

## Why CYANHEM

When a single AI session runs for a long stretch, it easily falls into the blind spot of **planning, implementing, and approving its own work**. CYANHEM separates direction, implementation, verification, and sign-off into structured stages across two models of your choice:

| Capability | Details |
| :--- | :--- |
| **Selectable A-guides-B Pair** | Pick any Guide (**A**) and Builder (**B**) from **Codex CLI**, **Antigravity CLI**, and **DeepSeek API**, with one-click swap (`⇄`) and optional CLI `--model` overrides. |
| **Bilingual Desktop UI** | Launches in **English** by default with instant live switching to **简体中文** from the sidebar (`中文 / EN`) or Settings — no restart required, full cross-language archive compatibility. |
| **Native DeepSeek API Support** | Supports `deepseek-reasoner` (preserving `reasoning_content` across multi-turn tool calls) and `deepseek-chat`; API keys are encrypted locally via Windows DPAPI, with zero-token `/models` connection testing and workspace-sandboxed file tools. |
| **Challenge, Approve, Then Write** | Model A drafts milestones and rationale, Model B critiques read-only (`AGREE` / `CHANGE`), and execution pauses at a **Human Approval Gate** by default — clock paused, zero model calls until you approve. |
| **Dynamic Milestones & Cross-Review** | Run either fixed assignment (A guides/reviews, B implements) or dynamic milestone rotation (A and B alternate milestones and cross-review each other). Execution reports are stripped from review prompts, and visual criteria require inspecting actual rendered screenshots. |
| **Real Local Tests & Independent Audit** | Optional PowerShell verification forces rework on any non-zero exit code. Add specialized review lenses (Functional / Architecture / Testing / UI / Regression) plus a fresh-session **Independent Final Audit** that rolls back to the earliest affected milestone on veto. |
| **Project Memory & Non-Intrusive Checkpoints** | Completed same-directory session summaries are recalled only during planning (never during reviews/audits). Optional local Git checkpoints write snapshots via a temporary `GIT_INDEX_FILE` without touching your staging area, restoring only to a separate directory. |

---

## How a Collaboration Flows

```mermaid
flowchart LR
    A["01 Plan<br/>Guide A · Read-only"] --> B["02 Peer Challenge<br/>Builder B · Read-only"]
    B -->|CHANGE Adjudication| A
    B -->|AGREE| C{"03 Human Approval<br/>You · Clock Paused"}
    C -->|Request Changes| A
    C -->|Approve & Build| D["04 Milestone Build<br/>M1..M6"]
    D --> E["05 Local Verify<br/>Optional PowerShell"]
    E -->|Non-zero Exit| D
    E -->|Exit 0| F["06 Cross-Review<br/>Other Model · Isolated"]
    F -->|REVISE| D
    F -->|Next Milestone| D
    F -->|All Milestones Passed| G["07 Special Lenses<br/>Func/Arch/Test/UI/Reg"]
    G -->|Veto Rollback| D
    G -->|PASS| H["08 Independent Audit<br/>Fresh Read-only Session"]
    H -->|Veto Rollback| D
    H -->|PASS| I(["Done"])
```

| Stage | Actor | Pass Condition |
| :--- | :--- | :--- |
| **Plan** | Guide (A), read-only | Splits work into 1–6 milestones and 1–12 numbered acceptance criteria with rationale and steps |
| **Peer Challenge** | Builder (B), read-only | Outputs `AGREE` or `CHANGE` with concrete evidence and alternatives (at most one adjudication pass) |
| **Human Approval** *(on by default)* | You | Inspect the milestone tree and click **Approve & Build**, or enter feedback to **Request Changes** |
| **Milestone Build** | Fixed: B · Dynamic: A or B per milestone | Implements only the active milestone's criteria and reports changed paths, test results, and visual evidence |
| **Local Verify** *(optional)* | Windows PowerShell 5.1 | User-configured command exits with code `0`; non-zero exit immediately triggers rework |
| **Cross-Review** | Opposite model, read-only | Execution report is excluded; every criterion needs explicit `OK`/`FIX` evidence with strict format checks |
| **Special Review** *(optional)* | Opposite model, read-only *(no self-review)* | Audits the full checklist across selected lenses; UI criteria require viewing rendered screenshots |
| **Independent Audit** *(on by default)* | Fresh read-only session | Re-evaluates the workspace without prior reports or verdicts; any defect rewinds to the earliest affected milestone |

---

## Interface Preview

### Human Approval & Milestone Tree
Execution pauses automatically after peer challenge with the timer stopped, showing the milestone tree, rationale, and acceptance criteria on the right before any project file is modified.

<img src="docs/approval.png" alt="CYANHEM human approval screen and milestone tree" width="96%"/>

### Specialized Review Veto, Rework & Final Audit
Full audit trail with per-criterion verdicts, call/rework/duration stats, and one-click Markdown export.

<img src="docs/conversation.png" alt="CYANHEM conversation, rework, and final audit view" width="96%"/>

<details>
<summary><strong>More screenshots: Settings (Language / DeepSeek API / Budgets), Project Memory / Checkpoints &amp; Chinese UI</strong></summary>

<br/>

**Settings: Interface Language, Automation Limits, Custom Models &amp; DeepSeek API**

<img src="docs/settings.png" alt="CYANHEM settings dialog with Language and DeepSeek API configuration" width="66%"/>

<br/>

**Project Memory &amp; Local Git Checkpoint Restore**

<img src="docs/memory.png" alt="CYANHEM project memory and Git checkpoints dialog" width="68%"/>

<br/>

**Instant Switch to Simplified Chinese (`中文 / EN`)**

<img src="docs/welcome-zh.png" alt="CYANHEM Simplified Chinese interface" width="88%"/>

</details>

---

## Quick Start

1. **Run CYANHEM**: Download the single-file [`CYANHEM.exe`](https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe) (Windows 10/11, requires built-in .NET Framework 4.8, unsigned; verify SHA-256 on the [Releases](https://github.com/Yuer-1218/CYANHEM/releases) page or build from source). Click **`中文 / EN`** in the bottom-left sidebar anytime to switch between English and 简体中文.
2. **Try the Offline Demo First**: Pick any **Guide (A) → Builder (B)** pair on the welcome screen and click **Local Demo** in the bottom-left. With zero login, zero network calls, and zero file edits, it walks through planning, peer challenge, human approval, role-switching execution, UI special-review rework, and independent audit.
3. **Connect Your Chosen Models** *(preflight checks only the pair selected for the session)*:
   - **Codex CLI**: Install [Codex CLI](https://developers.openai.com/codex/cli/) and verify login with `codex login status`.
   - **Antigravity CLI**: Install [Antigravity CLI](https://antigravity.google/) and verify login with `agy login --status`.
   - **DeepSeek API**: Open **Settings**, enter your DeepSeek API Key (encrypted locally via Windows DPAPI) or set the `DEEPSEEK_API_KEY` environment variable, and click **Test** (calls `GET /models`, consuming zero tokens).
4. **Start a Real Collaboration**: Pick a backed-up project folder, describe your goal, constraints, and acceptance criteria, optionally configure a verify command (e.g., `npm.cmd test`) and run limit, create the session, and click **Start**.

> **Example Task Prompt**  
> Add "All / Completed / Active" filters to the task list while preserving existing sort order and storage format. Show an empty-state message with a one-click reset button when no items match. Add filter and reset tests and verify existing data still loads after refresh.

---

## Long-Running Safeguards, Budgets & Recovery

- **Four Independent Boundaries**: Batch round limit (1–24, default 12), single-run duration limit (1–1440 min, default 480), CLI/verification idle timeout (5–240 min, default 45), and optional **Total Call Budget** (0–500, default unlimited). The run clock automatically pauses while waiting for human approval.
- **Stuck & Quota Protection**: Automatically pauses after 3 consecutive rounds stuck on the same failing criteria or test exit code; retries once on malformed protocol output; detects HTTP `402` (insufficient balance), `429` (rate/quota limit), and permission blocks, pausing safely so you can resume from the saved checkpoint once recovered.
- **Atomic Persistence & Mid-Run Adjustments**: Session state is written atomically via temp-file replacement with `.bak` recovery. Adding follow-up notes or switching the project folder automatically invalidates stale plans/approvals and triggers replanning.

---

## Project Memory & Git Checkpoints

- **Project Memory *(on by default, toggleable)***: During planning only, recalls up to 3 completed same-directory sessions ranked by keyword overlap and recency (`yyyy-MM-dd HH:mm`, with newer-wins conflict guidance), summarizing decisions, handoffs, and past rework issues. Never injected into reviews, special lenses, or final audits.
- **Local Git Checkpoints *(optional, off by default)***: Before first implementation and after each passed milestone, writes a tree snapshot to `refs/cyanhem/<sessionId>/<tree>` using an isolated temporary `GIT_INDEX_FILE`. Your real Git staging area stays untouched, `.gitignore` rules are respected, and restores are extracted only to `%LOCALAPPDATA%\CYANHEM-Restored\<id>` without overwriting your workspace.
- **Privacy Notice**: Git checkpoints capture tracked files plus all **untracked non-ignored** files. Before enabling, confirm your project folder does not contain unignored secrets or private files.

---

## Permissions, Security & Profile Isolation

- **Conservative Public Defaults**: `CYANHEM.exe` disables Antigravity full-tool auto-approval by default (using `accept-edits` mode). Codex executes within `workspace-write` sandbox when building. DeepSeek API exposes strictly workspace-confined tools (blocking `..` traversal and `.git` writes), with zero write tools exposed during read-only stages.
- **Elevated Permissions Warning**: Manually enabling Antigravity full auto-approval skips CLI tool prompts and executes under your current Windows user permissions (not confined strictly to the selected directory). Local verification commands also run under your current Windows user in PowerShell 5.1. Use isolated working copies for untrusted tasks.
- **Local Data Storage**: The public build stores settings and session archives in `%LOCALAPPDATA%\CYANHEM` (DeepSeek API Key is DPAPI-encrypted; session transcripts are plain local JSON — review before sharing exported Markdown). The personal build uses an isolated `%LOCALAPPDATA%\CYANHEM-Personal` directory.

---

## Build from Source

Zero external NuGet packages required. On Windows x64 with **PowerShell 7.4+**, CYANHEM compiles directly against system .NET Framework 4.8 using the Roslyn compiler bundled with PowerShell:

```powershell
# Run all 191 offline tests (mock CLIs, local loopback DeepSeek HTTP mock, temp Git repo, EN/ZH WPF UI render)
.\test.ps1

# Build the public single-file EXE (Antigravity full auto-approval OFF by default)
.\build.ps1
.\CYANHEM.exe
```

- `-LiveSmoke` is strictly opt-in for real online verification and is excluded from the default `.\test.ps1` run.
- For trusted personal use only (enables Antigravity full auto-approval by default with an isolated profile directory):

```powershell
.\build.ps1 -Name CYANHEM-Personal -Personal
```

---

<div align="center">
  <sub>CYANHEM is an independent open-source project (MIT License) with no official affiliation with OpenAI, Google, or DeepSeek. Third-party CLIs and API services remain subject to their respective licenses and billing terms.</sub>
</div>
