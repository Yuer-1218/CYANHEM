<div align="center">

# CYANHEM

<p><strong>English</strong> &nbsp;|&nbsp; <a href="README.zh-CN.md">简体中文</a></p>

**Cross-platform multi-model coding collaboration CLI (A-guides-B)**<br/>
Pair any two of **Codex CLI**, **Antigravity CLI**, and **DeepSeek API** to plan, peer-challenge, pause for human approval, build by milestone, run real local tests, cross-review in isolation, and pass an independent final audit.<br/>
<sub><em>Zero external npm dependencies · Works on Linux, macOS, and Windows · English by default (<code>--lang zh</code> for 简体中文)</em></sub>

<p>
  <a href="https://github.com/Yuer-1218/CYANHEM/actions/workflows/ci.yml">
    <img src="https://github.com/Yuer-1218/CYANHEM/actions/workflows/ci.yml/badge.svg" alt="CI Status"/>
  </a>
  <img src="https://img.shields.io/badge/Platform-Linux%20%7C%20macOS%20%7C%20Windows-161E26?style=flat-square&color=2C626C" alt="Linux | macOS | Windows"/>
  <img src="https://img.shields.io/badge/Runtime-Node.js%20%E2%89%A5%2018%20%C2%B7%200%20Deps-161E26?style=flat-square&color=3FA89A" alt="Node.js >= 18 · Zero Dependencies"/>
  <img src="https://img.shields.io/badge/Version-v0.4.0-4DC9DE?style=flat-square&labelColor=161E26" alt="v0.4.0"/>
  <img src="https://img.shields.io/badge/UI-English%20%2F%20%E7%AE%80%E4%BD%93%E4%B8%AD%E6%96%87-4DC9DE?style=flat-square&labelColor=161E26" alt="English / 简体中文"/>
  <img src="https://img.shields.io/badge/License-MIT-75B9FE?style=flat-square&labelColor=161E26" alt="MIT License"/>
</p>

<p>
  <a href="#quick-start"><strong>Quick Start (CLI)</strong></a>
  &nbsp;·&nbsp;
  <a href="#cli-commands">Commands</a>
  &nbsp;·&nbsp;
  <a href="docs/workflow.md">Workflow Design</a>
  &nbsp;·&nbsp;
  <a href="#optional-windows-desktop-studio">Windows Desktop (Optional)</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/Yuer-1218/CYANHEM/releases">Releases</a>
</p>

</div>

---

## Quick Start

Requires **Node.js 18+** on **Linux, macOS, or Windows** — zero third-party npm packages to install.

### 1. Try the Offline Demo (No Login, No API Key, No Files Modified)

```bash
# Run directly with npx
npx github:Yuer-1218/CYANHEM demo

# Or install globally
npm install -g github:Yuer-1218/CYANHEM
cyanhem demo

# Try DeepSeek guiding Antigravity in Simplified Chinese
cyanhem demo -a DeepSeek -b Antigravity --lang zh
```

```text
CYANHEM  v0.4.0 · Local Demo (Codex guides Antigravity)
────────────────────────────────────────────────────────────────────
01 Plan        Codex         2 milestones (M1..M2), 2 acceptance criteria
02 Challenge   Antigravity   CHANGE → requested empty-state reset button
01 Adjudicate  Codex         Updated M2 plan & rationale

════════════════════════════════════════════════════════════════════
HUMAN APPROVAL GATE  ·  Clock Paused · Zero Model Calls
────────────────────────────────────────────────────────────────────
M1   Codex · Filter rules & ordering
    ○ AC1   Preserve original sort order when switching filters
M2   Antigravity · UI filter bar & empty state
    ○ AC2   Show empty-state message + one-click reset button
════════════════════════════════════════════════════════════════════
[A]pprove & Build / [R]equest Changes / [Q]uit: a
```

### 2. Check Your Environment & Connect Models

Preflight checks **only** the two providers selected for your session (`-a` and `-b`):

```bash
cyanhem doctor
```

- **Codex CLI**: Install [Codex CLI](https://developers.openai.com/codex/cli/) and sign in via `codex login`.
- **Antigravity CLI**: Install [Antigravity CLI](https://antigravity.google/) and sign in via `agy login`.
- **DeepSeek API**: Set `DEEPSEEK_API_KEY` or store it locally (`0600` permissions on Linux/macOS):

```bash
cyanhem config set deepseek-key sk-...
cyanhem config test-deepseek          # Zero-token GET /models check
```

### 3. Run a Real A-guides-B Collaboration

```bash
# Default: Codex guides Antigravity with real local test verification
cyanhem run "Add All/Completed/Active filters with empty-state reset button" \
  -d ./my-project \
  -v "npm test"

# DeepSeek guides Codex with custom lenses, call budget, and Git checkpoints
cyanhem run "Refactor auth middleware and add regression tests" \
  -a DeepSeek -b Codex \
  -d ./my-project \
  -v "npm test" \
  --lenses Func,Arch,Test \
  --budget 24 \
  --checkpoint
```

---

## Why CYANHEM

When a single coding agent runs end-to-end, it easily falls into the blind spot of **planning, implementing, and approving its own work**. CYANHEM turns collaboration into an explicit, auditable protocol between any two models you pick:

| Capability | Details |
| :--- | :--- |
| **Selectable A-guides-B Pair** | Pick any Guide (**A**) and Builder (**B**) from **Codex CLI**, **Antigravity CLI**, and **DeepSeek API**, with optional per-provider `--model` overrides (`codex-model`, `agy-model`, `deepseek-model`). |
| **Zero-Dependency Cross-Platform CLI** | Pure Node.js ESM (≥ 18). Runs natively in Linux, macOS, and Windows terminals, over SSH, or inside tmux/containers. Supports `NO_COLOR`, non-TTY pauses, and `Ctrl+C` graceful checkpointing. |
| **Native DeepSeek API Support** | Works with `deepseek-reasoner` (preserving `reasoning_content` across multi-turn tool loops) and `deepseek-chat`, using strictly workspace-sandboxed file tools (`..`, symlink escape, and `.git` writes blocked) with read-only snapshot fallback. |
| **Challenge, Approve, Then Write** | Guide A drafts milestones (M1–M6) and acceptance criteria (AC1–AC12), Builder B critiques read-only (`AGREE` / `CHANGE`), and execution pauses at a **Human Approval Gate** by default — clock paused, zero calls until you approve. |
| **Dynamic Milestones & Isolated Cross-Review** | Run fixed split (A guides/reviews, B builds) or dynamic rotation (A and B alternate milestones and cross-review each other). Execution reports are stripped from review prompts, and visual criteria require inspecting actual rendered screenshots. |
| **Real Local Verification & Independent Audit** | Local test commands run via `/bin/sh -c` (Linux/macOS) or PowerShell (Windows); any non-zero exit forces immediate rework. Specialized review lenses (`Func`/`Arch`/`Test`/`UI`/`Reg`) and a fresh-session **Independent Final Audit** rewind to the earliest affected milestone on veto. |
| **Project Memory & Non-Intrusive Git Checkpoints** | Completed same-directory session summaries are recalled only during planning (never during reviews/audits). Optional local Git checkpoints write snapshots via an isolated temp `GIT_INDEX_FILE` to `refs/cyanhem/<id>/<tree>` without touching your staging area. |
| **English Default + Simplified Chinese** | Defaults to English everywhere; switch via `--lang zh` or `cyanhem config set lang zh` with full cross-language session archive compatibility. |

---

## How a Collaboration Flows

```mermaid
flowchart LR
    A["01 Plan<br/>Guide A · Read-only"] --> B["02 Peer Challenge<br/>Builder B · Read-only"]
    B -->|CHANGE Adjudication| A
    B -->|AGREE| C{"03 Human Approval<br/>You · Clock Paused"}
    C -->|Request Changes| A
    C -->|Approve & Build| D["04 Milestone Build<br/>M1..M6"]
    D --> E["05 Local Verify<br/>/bin/sh or PowerShell"]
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
| **Human Approval** *(on by default)* | You | Inspect the milestone tree and press `[A]pprove`, `[R]equest Changes`, or `[Q]uit` |
| **Milestone Build** | Fixed: B · Dynamic: A or B per milestone | Implements only the active milestone's criteria and reports changed paths, test results, and visual evidence |
| **Local Verify** *(optional)* | `/bin/sh -c` or PowerShell | User-configured command exits with code `0`; non-zero exit immediately triggers rework |
| **Cross-Review** | Opposite model, read-only | Execution report is excluded; every criterion needs explicit `OK`/`FIX` evidence with strict format checks |
| **Special Review** *(optional)* | Opposite model, read-only *(no self-review)* | Audits the full checklist across selected lenses; UI criteria require viewing rendered screenshots |
| **Independent Audit** *(on by default)* | Fresh read-only session | Re-evaluates the workspace without prior reports or verdicts; any defect rewinds to the earliest affected milestone |

---

## CLI Commands

| Command | Description |
| :--- | :--- |
| `cyanhem demo [opts]` | Run the zero-login, zero-network offline walkthrough (`-a`, `-b`, `--auto-approve`, `--lang zh`) |
| `cyanhem run "<goal>" [opts]` | Create and start an A-guides-B collaboration session (alias: `start`) |
| `cyanhem resume <id> [opts]` | Resume a paused, interrupted, or approval-waiting session (unique ID prefix accepted) |
| `cyanhem note <id> "<text>"` | Append follow-up requirements to a session (invalidates stale plan/approval and replans) |
| `cyanhem list` | List saved sessions with status, pair, call count, and rework stats |
| `cyanhem show <id>` | Inspect a session's milestone tree, acceptance criteria, and recent log entries |
| `cyanhem export <id> [-o file]` | Export a full Markdown audit report (`stdout` or file) |
| `cyanhem checkpoints <id>` | List Git checkpoints for a session (`--restore <hash>` extracts to an isolated folder) |
| `cyanhem config get \| set \| test-deepseek` | View/update default language, provider models, budgets, or test DeepSeek `/models` |
| `cyanhem doctor` | Check Node version, `codex`, `agy`, `git`, and DeepSeek configuration |

<details>
<summary><strong>Common flags for <code>cyanhem run</code> and <code>cyanhem resume</code></strong></summary>

| Flag | Default | Description |
| :--- | :--- | :--- |
| `-d, --dir <path>` | current working dir | Target project directory |
| `-a, --primary <name>` | `Codex` | Guide model (`Codex`, `Antigravity`, `DeepSeek`) |
| `-b, --secondary <name>` | `Antigravity` | Builder model (`Codex`, `Antigravity`, `DeepSeek`) |
| `--dynamic` / `--fixed` | `--dynamic` | Rotate milestone ownership between A & B, or keep A=Guide / B=Builder |
| `-v, --verify <cmd>` | *(none)* | Local shell test command run after every milestone build |
| `--lenses <list>` | `Func,Test` | Comma-separated review lenses (`Func,Arch,Test,UI,Reg`) |
| `--no-approval` | off | Skip the interactive Human Approval Gate |
| `--no-audit` | off | Skip the final Independent Audit |
| `--no-memory` | off | Disable same-directory project memory recall during planning |
| `--checkpoint` | off | Capture non-intrusive local Git checkpoints before build & after passed milestones |
| `--rounds <n>` | `12` | Maximum rounds per run batch (`1–24`) |
| `--budget <n>` | `0` (unlimited) | Maximum total model calls (`0–500`) |
| `--duration <min>` | `480` | Max duration per run batch in minutes (`1–1440`) |
| `--timeout <min>` | `45` | Idle silence timeout for CLI/verify subprocesses (`5–240`) |
| `--approve-tools` | off | Pass `--dangerously-skip-permissions` to Antigravity during `Work` (use with caution) |
| `-y, --yes` | off | Skip the pre-run write-permission confirmation prompt |
| `--lang <en\|zh>` | saved setting (`en`) | Override CLI output language for this invocation |

</details>

---

## Safeguards, Security & Storage

- **Four Independent Boundaries**: Batch round limit (`1–24`), single-run duration (`1–1440 min`), idle silence timeout (`5–240 min`), and optional total call budget (`0–500`). The run timer pauses automatically at the Human Approval Gate.
- **Stuck & Quota Protection**: Automatically pauses after 3 consecutive rounds stuck on the same failing criteria or exit code; retries once on malformed protocol output; detects HTTP `402` (insufficient balance), `429` (rate/quota limit), and permission blocks so you can safely `cyanhem resume <id>` later.
- **Conservative Security Defaults**:
  - Antigravity runs in `accept-edits` mode by default (`--approve-tools` is off).
  - Codex uses `--sandbox workspace-write` for building and `--sandbox read-only` for planning/reviews.
  - DeepSeek API exposes strictly workspace-confined tools (blocking `..` traversal, symlink escapes outside root, and `.git` writes), with zero write tools during read-only stages.
  - Local verification commands execute under your current OS user shell — use isolated working copies or containers for untrusted repositories.
- **Local Config & Persistence**:
  - **Linux / macOS**: `$XDG_CONFIG_HOME/cyanhem` (default `~/.config/cyanhem`), with `settings.json` written at mode `0600`.
  - **Windows**: `%LOCALAPPDATA%\CYANHEM-CLI`.
  - Override anywhere with `CYANHEM_HOME=/path/to/dir`.
  - Session state is saved atomically (`.tmp` rename + `.bak` automatic recovery). Secrets matching API key/token patterns are redacted from logs.
  - **Git Checkpoint Privacy Note**: Checkpoints capture tracked files plus untracked non-ignored files; verify `.gitignore` excludes secrets before enabling `--checkpoint`.

---

## Optional Windows Desktop Studio

Prefer a native Windows GUI? The original zero-NuGet **Windows WPF Desktop Studio** is maintained under [`desktop-win/`](desktop-win/) and remains available as a single-file binary on the [Releases](https://github.com/Yuer-1218/CYANHEM/releases) page:

- Download [`CYANHEM.exe`](https://github.com/Yuer-1218/CYANHEM/releases/latest/download/CYANHEM.exe) (Windows 10/11, built-in .NET Framework 4.8, English default with live `中文 / EN` toggle, DPAPI-encrypted DeepSeek key).
- Or build from source inside `desktop-win/` using PowerShell 7.4+:

```powershell
cd desktop-win
.\test.ps1    # Runs 191 offline tests
.\build.ps1   # Builds CYANHEM.exe
```

<details>
<summary><strong>Preview Windows Desktop Studio screenshots</strong></summary>

<br/>

<img src="docs/welcome.png" alt="CYANHEM Windows Desktop welcome screen" width="92%"/>

<br/><br/>

<img src="docs/approval.png" alt="CYANHEM Windows Desktop human approval screen" width="92%"/>

<br/><br/>

<img src="docs/conversation.png" alt="CYANHEM Windows Desktop conversation and audit view" width="92%"/>

<br/><br/>

<img src="docs/settings.png" alt="CYANHEM Windows Desktop settings" width="66%"/>

<br/><br/>

<img src="docs/memory.png" alt="CYANHEM Windows Desktop project memory and Git checkpoints" width="68%"/>

<br/><br/>

<img src="docs/welcome-zh.png" alt="CYANHEM Windows Desktop Simplified Chinese UI" width="88%"/>

</details>

---

## Development & Testing

```bash
git clone https://github.com/Yuer-1218/CYANHEM.git
cd CYANHEM

# Run the full cross-platform offline test suite (Node built-in test runner, 0 deps)
npm test

# Run the local CLI directly
node bin/cyanhem.mjs demo --auto-approve
```

GitHub Actions automatically verifies every push across **Ubuntu (Node 18 / 20 / 22)**, **macOS (Node 20)**, and **Windows (Node 20 + desktop-win offline suite)**.

---

<div align="center">
  <sub>CYANHEM is an independent open-source project (MIT License) with no official affiliation with OpenAI, Google, or DeepSeek. Third-party CLIs and API services remain subject to their respective licenses and billing terms.</sub>
</div>
