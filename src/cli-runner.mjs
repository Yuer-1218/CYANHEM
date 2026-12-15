import crypto from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn, execFileSync } from 'node:child_process';
import { t, isZh } from './i18n.mjs';
import { Stage, clip, tagOf } from './workflow.mjs';

export function redact(value) {
  const noAnsi = String(value ?? '').replace(/\x1B\[[0-9;]*[A-Za-z]/g, '');
  return noAnsi.replace(
    /\b(?:sk-|AIza)[a-z0-9_-]{8,}|(?:bearer|token|api[_-]?key|password|authorization)\s*[:= ]+[^,\r\n]+/gi,
    t('[REDACTED]', '[已隐藏]'),
  );
}

export function isQuotaError(text) {
  return Boolean(text) && /quota|rate[\s_-]*limit|usage[\s_-]*limit|too many requests|\b429\b|\b402\b|insufficient[\s_-]*(?:quota|balance)|credit|billing|balance|exhausted|额度|配额|限额|余额/i.test(String(text));
}

function diagnosticDetail(stderr, stdout) {
  const lines = redact(`${stderr}\n${stdout}`).split(/[\r\n]+/).map((l) => l.trim()).filter(Boolean);
  const hit = [...lines].reverse().find((l) =>
    /error|failed|quota|rate[\s_-]*limit|usage[\s_-]*limit|too many requests|exhausted|credit|billing|unauthorized|denied|invalid|登录|错误|超时|限额|额度|配额|permission|not found|429|402|blocked/i.test(l),
  );
  return clip(hit || lines[lines.length - 1] || t('No diagnostics returned. Check login, permissions, and network.', '未返回诊断信息。请检查登录、权限及网络状态。'), 500);
}

export function findBinary(name) {
  const isWin = process.platform === 'win32';
  const envPath = process.env.PATH || process.env.Path || '';
  const dirs = envPath.split(path.delimiter).filter(Boolean);
  if (isWin) {
    const local = process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local');
    const pf = process.env.ProgramFiles || 'C:\\Program Files';
    if (name === 'agy') dirs.push(path.join(local, 'agy', 'bin'));
    else if (name === 'codex') dirs.push(path.join(local, 'Programs', 'OpenAI', 'Codex', 'bin'));
    else if (name === 'git') dirs.push(path.join(pf, 'Git', 'cmd'), path.join(pf, 'Git', 'bin'), path.join(local, 'Programs', 'Git', 'cmd'));
  } else {
    dirs.push(path.join(os.homedir(), '.local', 'bin'), '/opt/homebrew/bin', '/usr/local/bin', '/usr/bin');
  }

  const exts = isWin ? ['.exe', '.cmd', '.bat'] : [''];
  for (const dir of dirs) {
    const cleanDir = dir.trim().replace(/^"|"$/g, '');
    if (!cleanDir || !path.isAbsolute(cleanDir)) continue;
    for (const ext of exts) {
      const candidate = path.join(cleanDir, `${name}${ext}`);
      try {
        if (!fs.existsSync(candidate) || !fs.statSync(candidate).isFile()) continue;
        if (!isWin) fs.accessSync(candidate, fs.constants.X_OK);
        return candidate;
      } catch {
        // continue
      }
    }
  }
  return null;
}

function killProcessTree(child) {
  if (!child || !child.pid || child.killed) return;
  try {
    if (process.platform === 'win32') {
      try {
        execFileSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore', timeout: 4000 });
      } catch {
        try { child.kill('SIGKILL'); } catch { /* ignore */ }
      }
    } else {
      try {
        process.kill(-child.pid, 'SIGTERM');
      } catch {
        try { child.kill('SIGTERM'); } catch { /* ignore */ }
      }
      setTimeout(() => {
        try { process.kill(-child.pid, 'SIGKILL'); } catch { /* ignore */ }
      }, 1000).unref();
    }
  } catch { /* ignore */ }
}

function quoteCmdArg(value) {
  // Neutralize CR/LF so cmd.exe never splits a command line on newlines.
  const clean = String(value ?? '').replace(/[\r\n]+/g, ' ');
  if (clean.length === 0) return '""';
  // Escape backslashes preceding a quote and double-quotes for C-runtime argv,
  // and wrap in quotes so spaces and cmd metacharacters (& | < > ^) stay literal.
  const escaped = clean
    .replace(/(\\*)"/g, '$1$1\\"')
    .replace(/(\\+)$/, '$1$1')
    .replace(/%/g, '%%');
  return `"${escaped}"`;
}

function spawnCrossPlatform(exe, args, options) {
  const isWinBatch = process.platform === 'win32' && /\.(cmd|bat)$/i.test(exe);
  if (isWinBatch) {
    const inner = [quoteCmdArg(exe), ...args.map(quoteCmdArg)].join(' ');
    // cmd.exe /s /c strips the outer pair of quotes and executes `inner` verbatim.
    return spawn(process.env.ComSpec || 'cmd.exe', ['/d', '/s', '/c', `"${inner}"`], {
      ...options,
      windowsHide: true,
      windowsVerbatimArguments: true,
    });
  }
  return spawn(exe, args, {
    ...options,
    detached: process.platform !== 'win32',
    windowsHide: true,
  });
}

export function isSignedIn(status) {
  return status === 'Signed in' || status === '已登录';
}

export function checkLogin(tool) {
  const exe = findBinary(tool);
  if (!exe) throw new Error(t(`${tool} executable not found on PATH.`, `未在 PATH 中找到 ${tool} 可执行文件。`));
  const args = tool === 'agy' ? ['login', '--status'] : ['login', 'status'];
  return new Promise((resolve, reject) => {
    const child = spawnCrossPlatform(exe, args, { stdio: ['ignore', 'pipe', 'pipe'] });
    const timer = setTimeout(() => {
      killProcessTree(child);
      reject(new Error(t(`${tool} login status check timed out.`, `${tool} 登录状态检查超时。`)));
    }, 12000);
    child.on('error', (err) => { clearTimeout(timer); reject(err); });
    child.on('close', (code) => {
      clearTimeout(timer);
      if (code === 0) resolve(t('Signed in', '已登录'));
      else resolve(t(`Not signed in — run "${tool === 'agy' ? 'agy login' : 'codex login'}"`, `未登录 — 请在终端运行 ${tool === 'agy' ? 'agy login' : 'codex login'}`));
    });
  });
}

export function invokeCli({
  stage,
  directory,
  prompt,
  timeoutMinutes = 45,
  runRemainingMs = 8 * 3600 * 1000,
  approveTools = false,
  onProgress = null,
  signal = null,
  actor = null,
  idleLimitMs = null,
  model = '',
}) {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      const err = new Error('Aborted');
      err.name = 'AbortError';
      return reject(err);
    }
    const writing = stage === Stage.Work;
    const isAgy = actor == null ? writing : actor === 'Antigravity';
    const tool = isAgy ? 'agy' : 'codex';
    const exe = findBinary(tool);
    if (!exe) return reject(new Error(t(`${tool} executable not found on PATH.`, `未找到 ${tool}，请检查安装与 PATH。`)));
    if (!directory || !fs.existsSync(directory)) {
      return reject(new Error(t('Project directory is missing or inaccessible.', '项目目录已移动或不可访问。')));
    }

    const outFile = path.join(os.tmpdir(), `cyanhem-${crypto.randomBytes(12).toString('hex')}.txt`);
    const args = [];
    if (isAgy) {
      if (writing) args.push('--mode', 'accept-edits');
      else args.push('--mode', 'plan', '--sandbox');
      if (model && model.trim()) args.push('--model', model.trim());
      args.push('--disable-slash-commands', '--output-format', 'text', '--print', prompt);
      if (writing && approveTools) args.push('--dangerously-skip-permissions');
    } else {
      args.push('exec', '--sandbox', writing ? 'workspace-write' : 'read-only');
      if (model && model.trim()) args.push('--model', model.trim());
      args.push('--skip-git-repo-check', '--ephemeral', '--color', 'never', '-C', directory, '-o', outFile, '-');
    }

    const child = spawnCrossPlatform(exe, args, { cwd: directory, stdio: ['pipe', 'pipe', 'pipe'] });
    const startedAt = Date.now();
    let lastActivity = Date.now();
    let lastProgressAt = 0;
    let stdout = '';
    let stderr = '';
    let settled = false;

    const cleanup = () => {
      clearInterval(watch);
      if (signal) signal.removeEventListener('abort', onAbort);
      try { if (!isAgy && fs.existsSync(outFile)) fs.unlinkSync(outFile); } catch { /* ignore */ }
    };

    const fail = (err) => {
      if (settled) return;
      settled = true;
      killProcessTree(child);
      cleanup();
      reject(err);
    };

    const onAbort = () => {
      const err = new Error(t('Operation canceled.', '操作已取消。'));
      err.name = 'AbortError';
      fail(err);
    };
    if (signal) signal.addEventListener('abort', onAbort, { once: true });

    const maxIdle = idleLimitMs ?? Math.max(1, timeoutMinutes) * 60 * 1000;
    const watch = setInterval(() => {
      const now = Date.now();
      if (now - startedAt >= runRemainingMs) {
        const err = new Error(t('Single-run duration limit reached.', '本次自动协作达到设置的运行时限。'));
        err.name = 'TimeoutError';
        fail(err);
        return;
      }
      if (now - lastActivity >= maxIdle) {
        const label = idleLimitMs != null
          ? `${(idleLimitMs / 1000).toFixed(1)}${t(' s', ' 秒')}`
          : `${timeoutMinutes}${t(' min', ' 分钟')}`;
        const err = new Error(t(`CLI produced no output for ${label} and was stopped.`, `命令行 ${label}没有新输出，已自动停止。`));
        err.name = 'TimeoutError';
        fail(err);
      }
    }, 150);

    const handleChunk = (chunk, isErr) => {
      lastActivity = Date.now();
      const text = chunk.toString('utf8');
      if (isErr) {
        stderr += text;
        if (stderr.length > 8192) stderr = stderr.slice(stderr.length - 8192);
      } else if (stdout.length < 100000) {
        stdout += text.slice(0, 100000 - stdout.length);
      }
      if (onProgress && text.trim()) {
        const now = Date.now();
        if (lastProgressAt === 0 || now - lastProgressAt >= 2000) {
          lastProgressAt = now;
          onProgress(`${isAgy ? 'Antigravity' : 'Codex'}${t(' produced new output', ' 有新输出')}`);
        }
      }
    };

    child.stdout.on('data', (c) => handleChunk(c, false));
    child.stderr.on('data', (c) => handleChunk(c, true));
    child.stdin.on('error', () => { /* child exited before reading stdin */ });

    try {
      if (!isAgy) child.stdin.write(Buffer.from(prompt, 'utf8'));
      child.stdin.end();
    } catch { /* ignore */ }

    child.on('error', (err) => fail(err));
    child.on('close', (code) => {
      if (settled) return;
      settled = true;
      clearInterval(watch);
      if (signal) signal.removeEventListener('abort', onAbort);
      try {
        if (code !== 0) {
          throw new Error(`${tool} ${t('exit code', '退出码')} ${code} · ${diagnosticDetail(stderr, stdout)}`);
        }
        const response = isAgy ? stdout : (fs.existsSync(outFile) ? fs.readFileSync(outFile, 'utf8') : '');
        if (!response.trim()) {
          throw new Error(`${tool}${t(' returned no result · ', ' 未返回结果 · ')}${diagnosticDetail(stderr, '')}`);
        }
        if (response.length > 96000) {
          throw new Error(t('Response exceeded safe size limit; rejected.', '输出异常过长，本轮暂不采纳。'));
        }
        resolve(redact(response).trim());
      } catch (err) {
        reject(err);
      } finally {
        try { if (!isAgy && fs.existsSync(outFile)) fs.unlinkSync(outFile); } catch { /* ignore */ }
      }
    });
  });
}

export function runVerifyCommand({
  directory,
  command,
  runRemainingMs = 30 * 60 * 1000,
  idleLimitMs = null,
  signal = null,
}) {
  return new Promise((resolve, reject) => {
    if (!command || !String(command).trim()) {
      return reject(new Error(t('Local verify command is empty.', '本地验证命令为空。')));
    }
    if (signal?.aborted) {
      const err = new Error('Aborted');
      err.name = 'AbortError';
      return reject(err);
    }

    let child;
    if (process.platform === 'win32') {
      const psScript = `[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)\n$ErrorActionPreference='Stop'\n${command}\nif (!$?) { exit 1 }\nif ($null -ne $LASTEXITCODE) { exit $LASTEXITCODE }`;
      const encoded = Buffer.from(psScript, 'utf16le').toString('base64');
      const psExe = path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');
      child = spawn(psExe, ['-NoLogo', '-NoProfile', '-NonInteractive', '-EncodedCommand', encoded], {
        cwd: directory,
        stdio: ['ignore', 'pipe', 'pipe'],
        windowsHide: true,
      });
    } else {
      child = spawn('/bin/sh', ['-c', command], {
        cwd: directory,
        detached: true,
        stdio: ['ignore', 'pipe', 'pipe'],
      });
    }

    const startedAt = Date.now();
    let lastActivity = Date.now();
    let outBuf = '';
    let errBuf = '';
    let settled = false;

    const cleanup = () => {
      clearInterval(watch);
      if (signal) signal.removeEventListener('abort', onAbort);
    };

    const fail = (err) => {
      if (settled) return;
      settled = true;
      killProcessTree(child);
      cleanup();
      reject(err);
    };

    const onAbort = () => {
      const err = new Error(t('Verification canceled.', '验证已取消。'));
      err.name = 'AbortError';
      fail(err);
    };
    if (signal) signal.addEventListener('abort', onAbort, { once: true });

    const watch = setInterval(() => {
      const now = Date.now();
      if (now - startedAt >= runRemainingMs) {
        const err = new Error(t('Local verification timed out.', '本地验证超时。'));
        err.name = 'TimeoutError';
        fail(err);
        return;
      }
      if (idleLimitMs != null && now - lastActivity >= idleLimitMs) {
        const err = new Error(t('Local verification produced no output and was stopped.', '本地验证长时间没有新输出，已自动停止。'));
        err.name = 'TimeoutError';
        fail(err);
      }
    }, 120);

    const appendTail = (prev, chunk) => {
      const merged = prev + chunk.toString('utf8');
      return merged.length > 6000 ? merged.slice(merged.length - 6000) : merged;
    };

    child.stdout.on('data', (c) => { lastActivity = Date.now(); outBuf = appendTail(outBuf, c); });
    child.stderr.on('data', (c) => { lastActivity = Date.now(); errBuf = appendTail(errBuf, c); });
    child.on('error', (err) => fail(err));
    child.on('close', (code) => {
      if (settled) return;
      settled = true;
      cleanup();
      resolve({ exitCode: code ?? 1, detail: redact(`${outBuf}\n${errBuf}`).trim() });
    });
  });
}

export async function demoReply(session, step, signal, delayMs = 260) {
  if (delayMs > 0) {
    await new Promise((resolve, reject) => {
      if (signal?.aborted) { const e = new Error('Aborted'); e.name = 'AbortError'; return reject(e); }
      const timer = setTimeout(() => {
        if (signal) signal.removeEventListener('abort', onAbort);
        resolve();
      }, delayMs);
      const onAbort = () => { clearTimeout(timer); const e = new Error('Aborted'); e.name = 'AbortError'; reject(e); };
      if (signal) signal.addEventListener('abort', onAbort, { once: true });
    });
  }

  const lead = session.lead();
  const partner = session.partner();
  const m1Owner = session.dynamic ? lead : partner;
  const m1Tag = tagOf(m1Owner);
  const m2Tag = tagOf(partner);

  if (!isZh()) {
    switch (step) {
      case Stage.Plan:
        if (!session.response && session.revision === 0) {
          return `PLAN\nAC1 | M1 | ${m1Tag} | Filter logic & sorting | Preserve original task order across All, Completed, and Active filters\nAC2 | M2 | ${m2Tag} | UI state & empty view | Show empty-state notice and reset action when no tasks match\nSTEPS\nM1: Add pure status-filter function and unit tests without altering sort order or storage.\nM2: Wire filter bar, empty-state notice, reset action, and UI verification.`;
        }
        if (!session.response) {
          return `PLAN\nAC1 | M1 | ${m1Tag} | Filter logic & sorting | Preserve original task order across All, Completed, and Active filters\nAC2 | M2 | ${m2Tag} | UI state & empty view | Apply feedback and render empty-state notice with one-click reset\nSTEPS\nM1: Re-verify filtering stability and edge cases per latest feedback.\nM2: Implement feedback updates, empty-state notice, reset action, and render check.`;
        }
        return `PLAN\nAC1 | M1 | ${m1Tag} | Filter logic & sorting | Preserve original order across all filters including empty collections\nAC2 | M2 | ${m2Tag} | UI state & empty view | Render empty-state notice, one-click reset button, and screenshot check\nSTEPS\nAdjudication: Adopted ${partner}'s recommendation for empty-collection coverage and one-click reset; kept M1/M2 split.\nM1: ${m1Owner} implements pure filter helper, empty-collection edge cases, and sort regression tests.\nM2: ${partner} implements filter bar, empty-state notice, one-click reset button, and rendered screenshot check.`;
      case Stage.Challenge:
        return 'CHANGE\nRecommend explicit empty-collection coverage in M1 and a one-click reset button in M2, verified via actual rendered screenshots.';
      case Stage.Work:
        if (session.current === 1) return `Simulated M1 completed by ${m1Owner}: added FilterTasks helper preserving input order and empty sets; unit tests pass.`;
        if (session.reworks === 0) return `Simulated M2 completed by ${partner}: wired All / Completed / Active filter bar and empty-state text; standard filter switches pass.`;
        return `Simulated M2 rework completed by ${partner}: added one-click Reset button to empty state, re-captured rendered screenshot, and added regression tests.`;
      case Stage.Review:
        if (session.current === 1) return 'PASS\nAC1 | OK | Independently verified FilterTasks logic and sort tests across all three filters and empty collections.';
        if (session.reworks === 0) return 'PASS\nAC2 | OK | Filter bar and empty-state copy are in place; advancing to specialized UI review.';
        return 'PASS\nAC2 | OK | Inspected updated empty-state screenshot and reset regression test; one-click reset restores all items.';
      case Stage.Special:
        if (session.reworks === 0) return 'REVISE\nAC1 | OK | Filter order and empty-collection logic verified.\nAC2 | FIX | Inspected rendered empty-state screenshot and found the one-click Reset button missing; return to M2 and re-capture screenshot.';
        return 'PASS\nAC1 | OK | Sort order and empty-collection edge cases passed special review.\nAC2 | OK | Inspected updated rendered screenshot; empty-state copy, reset button, and alignment all check out.';
      case Stage.Audit:
        return 'PASS\nAC1 | OK | Independent audit confirmed sort stability and unchanged storage format.\nAC2 | OK | Independent audit verified empty-state screenshot, one-click reset, and regression suite.';
      default:
        return 'PASS\nAC1 | OK | Verified\nAC2 | OK | Verified';
    }
  }

  switch (step) {
    case Stage.Plan:
      if (!session.response && session.revision === 0) {
        return `PLAN\nAC1 | M1 | ${m1Tag} | 筛选规则与排序逻辑 | 切换全部、已完成、未完成筛选时保留原始任务顺序\nAC2 | M2 | ${m2Tag} | 界面交互与空状态 | 筛选结果为空时展示空状态文案与重置入口\nSTEPS\nM1: 新增状态筛选纯函数与单元测试，保持原有排序与存储格式。\nM2: 接入界面筛选栏、空状态提示与重置按钮，并补充界面验证。`;
      }
      if (!session.response) {
        return `PLAN\nAC1 | M1 | ${m1Tag} | 筛选规则与排序逻辑 | 切换全部、已完成、未完成筛选时保留原始任务顺序\nAC2 | M2 | ${m2Tag} | 界面交互与空状态 | 落实补充要求并展示空状态文案与一键重置\nSTEPS\nM1: 按最新要求核对筛选逻辑与排序稳定性，补充边界测试。\nM2: 落实用户退回意见，完善空状态提示、重置交互与渲染检查。`;
      }
      return `PLAN\nAC1 | M1 | ${m1Tag} | 筛选规则与排序逻辑 | 切换全部、已完成、未完成筛选时保留原始顺序并覆盖空集合\nAC2 | M2 | ${m2Tag} | 界面交互与空状态 | 筛选结果为空时展示空状态文案、一键重置与视觉校验\nSTEPS\n裁决说明：采纳 ${partner} 关于空集合边界和一键重置路径的建议，保留 M1/M2 分工。\nM1: ${m1Owner} 实现纯函数筛选、空集合边界和排序回归测试。\nM2: ${partner} 实现筛选条、空状态提示、一键重置及渲染截图核验。`;
    case Stage.Challenge:
      return 'CHANGE\n建议在 M1 明确空集合边界测试，在 M2 补充空状态一键重置按钮，并在视觉验收时以渲染截图为准。';
    case Stage.Work:
      if (session.current === 1) return `已模拟由 ${m1Owner} 完成 M1：新增 FilterTasks 筛选函数，保持输入顺序并覆盖空集合，排序单元测试全部通过。`;
      if (session.reworks === 0) return `已模拟由 ${partner} 完成 M2：接入全部 / 已完成 / 未完成筛选栏与空状态提示文案，常规切换验证通过。`;
      return `已模拟由 ${partner} 完成 M2 返工：为空状态补充一键重置按钮，重新生成空状态渲染截图并补齐回归测试。`;
    case Stage.Review:
      if (session.current === 1) return 'PASS\nAC1 | OK | 已独立检查筛选逻辑与排序测试，三种筛选及空集合均符合预期。';
      if (session.reworks === 0) return 'PASS\nAC2 | OK | 筛选切换与空状态文案已就位，转入专项界面复核。';
      return 'PASS\nAC2 | OK | 已检查更新后的空状态渲染截图与重置回归测试，一键重置可恢复全部列表。';
    case Stage.Special:
      if (session.reworks === 0) return 'REVISE\nAC1 | OK | 筛选排序与空集合逻辑完整。\nAC2 | FIX | 实际查看空状态渲染截图发现缺少一键重置按钮，请返回 M2 补齐并重拍截图验证。';
      return 'PASS\nAC1 | OK | 排序与空集合边界专项复核通过。\nAC2 | OK | 已查看更新后的空状态渲染截图，文案、重置按钮和对齐均正常。';
    case Stage.Audit:
      return 'PASS\nAC1 | OK | 独立终审确认排序稳定、存储格式保持不变。\nAC2 | OK | 独立终审核对空状态截图、一键重置与回归测试全部通过。';
    default:
      return 'PASS\nAC1 | OK | 核对通过\nAC2 | OK | 核对通过';
  }
}
