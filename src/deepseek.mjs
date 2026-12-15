import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { t } from './i18n.mjs';
import { Stage, clip, normalizePath } from './workflow.mjs';
import { findBinary, redact } from './cli-runner.mjs';

export const DEFAULT_DEEPSEEK_URL = 'https://api.deepseek.com';
export const DEFAULT_DEEPSEEK_MODEL = 'deepseek-reasoner';

const IGNORED_DIRS = new Set(['.git', 'node_modules', 'bin', 'obj', '.vs', '__pycache__', '.venv', 'venv']);

export function normalizeBaseUrl(raw) {
  const cleaned = (raw && String(raw).trim() ? String(raw).trim() : DEFAULT_DEEPSEEK_URL).replace(/\/+$/, '');
  let parsed;
  try { parsed = new URL(cleaned); } catch {
    throw new Error(t('DeepSeek Base URL must start with http:// or https://.', 'DeepSeek 接口地址必须以 http:// 或 https:// 开头。'));
  }
  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
    throw new Error(t('DeepSeek Base URL must start with http:// or https://.', 'DeepSeek 接口地址必须以 http:// 或 https:// 开头。'));
  }
  return cleaned;
}

function endpoint(baseUrl, suffix) {
  const root = normalizeBaseUrl(baseUrl);
  if (root.toLowerCase().endsWith('/chat/completions')) {
    return suffix === '/chat/completions' ? root : `${root.slice(0, -'/chat/completions'.length)}${suffix}`;
  }
  return `${root}${suffix}`;
}

function redactKey(text, apiKey) {
  let out = String(text ?? '');
  if (apiKey) out = out.split(apiKey).join(t('[REDACTED]', '[已隐藏]'));
  return redact(out);
}

class HttpStatusError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

async function fetchJson(method, url, apiKey, bodyObj, timeoutMs, signal) {
  const controller = new AbortController();
  const onParentAbort = () => controller.abort(signal.reason);
  if (signal) {
    if (signal.aborted) { const e = new Error('Aborted'); e.name = 'AbortError'; throw e; }
    signal.addEventListener('abort', onParentAbort, { once: true });
  }
  let timedOut = false;
  const timer = setTimeout(() => { timedOut = true; controller.abort(); }, Math.max(3000, timeoutMs));

  try {
    const res = await fetch(url, {
      method,
      headers: {
        Authorization: `Bearer ${apiKey}`,
        Accept: 'application/json',
        ...(bodyObj ? { 'Content-Type': 'application/json; charset=utf-8' } : {}),
      },
      body: bodyObj ? JSON.stringify(bodyObj) : undefined,
      signal: controller.signal,
    });
    const text = await res.text();
    if (!res.ok) {
      const clean = clip(redactKey(text || res.statusText, apiKey), 420);
      if (res.status === 401 || res.status === 403) {
        throw new Error(t(`Invalid DeepSeek API key or unauthorized (HTTP ${res.status}). Check config.`, `DeepSeek API 密钥无效或无权限（HTTP ${res.status}），请检查配置。`));
      }
      if (res.status === 402) {
        throw new Error(t(`DeepSeek insufficient balance (HTTP 402 · quota): ${clean}`, `DeepSeek 账户余额不足（HTTP 402 · insufficient balance / quota）：${clean}`));
      }
      if (res.status === 429) {
        throw new Error(t(`DeepSeek rate or quota limit reached (HTTP 429 · rate limit): ${clean}`, `DeepSeek API 触发速率或额度限制（HTTP 429 · rate limit）：${clean}`));
      }
      throw new HttpStatusError(res.status, `DeepSeek API HTTP ${res.status} · ${clean}`);
    }
    return JSON.parse(text);
  } catch (err) {
    if (signal?.aborted) {
      const abortErr = new Error(t('Operation canceled.', '操作已取消。'));
      abortErr.name = 'AbortError';
      throw abortErr;
    }
    if (timedOut) {
      const timeoutErr = new Error(t('DeepSeek API request timed out and was stopped.', 'DeepSeek API 请求超时，已自动停止。'));
      timeoutErr.name = 'TimeoutError';
      throw timeoutErr;
    }
    if (err instanceof HttpStatusError) throw err;
    throw new Error(redactKey(err.message || String(err), apiKey));
  } finally {
    clearTimeout(timer);
    if (signal) signal.removeEventListener('abort', onParentAbort);
  }
}

export async function testDeepSeekConnection({ apiKey, baseUrl = DEFAULT_DEEPSEEK_URL }, signal = null) {
  if (!apiKey || !String(apiKey).trim()) {
    throw new Error(t('DeepSeek API key not set. Run "cyanhem config set deepseek-key <key>" or set DEEPSEEK_API_KEY.', '请先配置 DeepSeek API Key，或设置环境变量 DEEPSEEK_API_KEY。'));
  }
  const data = await fetchJson('GET', endpoint(baseUrl, '/models'), String(apiKey).trim(), null, 15000, signal);
  const models = Array.isArray(data?.data) ? data.data.map((m) => m?.id).filter(Boolean).slice(0, 6) : [];
  return models.length > 0
    ? `${t('Connected · Models: ', '连接成功 · 可用模型：')}${models.join(', ')}`
    : t('Connected · Endpoint OK', '连接成功 · 接口响应正常');
}

export function resolveWorkspacePath(root, relative, forWrite = false) {
  const rootFull = normalizePath(root);
  if (!rootFull) throw new Error(t('Invalid workspace directory.', '无效工作区目录。'));
  const rel = String(relative ?? '').trim();
  if (!rel || rel === '.') {
    if (forWrite) throw new Error(t('Target file path cannot be empty.', '写入文件路径不能为空。'));
    return rootFull;
  }
  if (path.isAbsolute(rel)) {
    throw new Error(t(`Absolute paths outside workspace are blocked: ${rel}`, `禁止访问工作区之外的绝对路径：${rel}`));
  }
  const combined = path.resolve(rootFull, rel);
  const normCombined = normalizePath(combined);
  const relFromRoot = path.relative(rootFull, normCombined);
  if (relFromRoot.startsWith('..') || path.isAbsolute(relFromRoot)) {
    throw new Error(t(`Path escapes project directory: ${rel}`, `禁止越出项目目录访问：${rel}`));
  }
  const unixRel = relFromRoot.replace(/\\/g, '/').toLowerCase();
  if (forWrite && (unixRel === '.git' || unixRel.startsWith('.git/'))) {
    throw new Error(t('Modifying .git directory directly is blocked.', '禁止直接修改 .git 目录。'));
  }
  try {
    const realRoot = fs.existsSync(rootFull) ? fs.realpathSync(rootFull) : rootFull;
    let probe = normCombined;
    while (!fs.existsSync(probe)) {
      const parent = path.dirname(probe);
      if (parent === probe) break;
      probe = parent;
    }
    if (fs.existsSync(probe)) {
      const realProbe = fs.realpathSync(probe);
      const realRel = path.relative(realRoot, realProbe);
      if (realRel.startsWith('..') || path.isAbsolute(realRel)) {
        throw new Error(t(`Symlink escapes project directory: ${rel}`, `禁止通过符号链接越出项目目录：${rel}`));
      }
    }
  } catch (err) {
    if (err instanceof Error && /escapes|符号链接/.test(err.message)) throw err;
  }
  return normCombined;
}

function listFiles(root, subPath, maxEntries) {
  const target = resolveWorkspacePath(root, subPath, false);
  if (!fs.existsSync(target) || !fs.statSync(target).isDirectory()) return `Directory not found: ${subPath}`;
  const limit = Math.max(10, Math.min(250, Number(maxEntries) > 0 ? Number(maxEntries) : 120));
  const rootFull = normalizePath(root);
  const results = [];
  const walk = (dir) => {
    if (results.length >= limit) return;
    const entries = fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name));
    for (const ent of entries) {
      if (results.length >= limit) return;
      if (ent.isFile()) {
        const full = path.join(dir, ent.name);
        const rel = path.relative(rootFull, full).replace(/\\/g, '/');
        let size = 0;
        try { size = fs.statSync(full).size; } catch { /* ignore */ }
        results.push(`${rel} (${size}B)`);
      }
    }
    for (const ent of entries) {
      if (results.length >= limit) return;
      if (ent.isDirectory() && !IGNORED_DIRS.has(ent.name.toLowerCase())) {
        walk(path.join(dir, ent.name));
      }
    }
  };
  walk(target);
  if (results.length === 0) return '(empty directory)';
  return results.join('\n') + (results.length >= limit ? `\n...(truncated at ${limit} entries)` : '');
}

function readWorkspaceFile(root, filePath, startLine, maxLines) {
  const target = resolveWorkspacePath(root, filePath, false);
  if (!fs.existsSync(target) || !fs.statSync(target).isFile()) return `File not found: ${filePath}`;
  const stat = fs.statSync(target);
  if (stat.size > 2 * 1024 * 1024) return 'File exceeds 2 MB; use search_text first.';
  const buf = fs.readFileSync(target);
  const sampleLen = Math.min(4096, buf.length);
  for (let i = 0; i < sampleLen; i += 1) {
    if (buf[i] === 0) return `Binary file detected, cannot read as text: ${filePath}`;
  }
  const lines = buf.toString('utf8').replace(/\r\n/g, '\n').split('\n');
  const start = Math.max(1, Number(startLine) > 0 ? Number(startLine) : 1);
  const count = Math.max(1, Math.min(250, Number(maxLines) > 0 ? Number(maxLines) : 200));
  if (start > lines.length && lines.length > 0) return `File has ${lines.length} lines; start_line ${start} out of range.`;
  const end = Math.min(lines.length, start + count - 1);
  const out = [`[${filePath} lines ${start}-${end} / ${lines.length}]`];
  let chars = out[0].length;
  for (let i = start - 1; i < end; i += 1) {
    const row = `${i + 1}: ${lines[i]}`;
    out.push(row);
    chars += row.length + 1;
    if (chars > 22000) { out.push('...(truncated)'); break; }
  }
  return out.join('\n');
}

function searchText(root, query, subPath) {
  if (!query || !String(query).trim()) return 'Query cannot be empty.';
  const needle = String(query).toLowerCase();
  const target = resolveWorkspacePath(root, subPath, false);
  const rootFull = normalizePath(root);
  const hits = [];
  const scanFile = (file) => {
    if (hits.length >= 60) return;
    try {
      const stat = fs.statSync(file);
      if (stat.size > 1024 * 1024) return;
      const buf = fs.readFileSync(file);
      if (buf.subarray(0, Math.min(2048, buf.length)).includes(0)) return;
      const rel = path.relative(rootFull, file).replace(/\\/g, '/');
      const lines = buf.toString('utf8').split(/\r?\n/);
      for (let i = 0; i < lines.length; i += 1) {
        if (lines[i].toLowerCase().includes(needle)) {
          hits.push(`${rel}:${i + 1}: ${clip(lines[i].trim(), 180)}`);
          if (hits.length >= 60) return;
        }
      }
    } catch { /* ignore */ }
  };
  const walk = (dir) => {
    if (hits.length >= 60) return;
    for (const ent of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, ent.name);
      if (ent.isFile()) scanFile(full);
      else if (ent.isDirectory() && !IGNORED_DIRS.has(ent.name.toLowerCase())) walk(full);
    }
  };
  if (!fs.existsSync(target)) return `Path not found: ${subPath}`;
  if (fs.statSync(target).isFile()) scanFile(target);
  else walk(target);
  return hits.length === 0 ? 'No matches found.' : hits.join('\n');
}

function gitDiff(root) {
  const git = findBinary('git');
  if (!git) return 'git not found; use list_files and read_file instead.';
  const run = (args) => {
    try {
      return execFileSync(git, args, {
        cwd: root,
        env: { ...process.env, GIT_TERMINAL_PROMPT: '0' },
        encoding: 'utf8',
        timeout: 15000,
        stdio: ['ignore', 'pipe', 'pipe'],
      }).trim();
    } catch { return ''; }
  };
  if (run(['rev-parse', '--is-inside-work-tree']) !== 'true') return 'Directory is not a Git repository.';
  const status = run(['status', '--short']);
  const diff = run(['diff', '--no-color']);
  return `[git status]\n${status ? clip(status, 2000) : '(clean)'}\n[git diff]\n${diff ? clip(diff, 8000) : '(no unstaged diff)'}`;
}

function writeWorkspaceFile(root, filePath, content) {
  const target = resolveWorkspacePath(root, filePath, true);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  const text = String(content ?? '');
  fs.writeFileSync(target, text, 'utf8');
  return `Wrote ${filePath} (${text.length} chars).`;
}

function replaceWorkspaceText(root, filePath, oldText, newText) {
  const target = resolveWorkspacePath(root, filePath, true);
  if (!fs.existsSync(target)) return `File not found: ${filePath}`;
  if (!oldText) return 'old_text cannot be empty.';
  const original = fs.readFileSync(target, 'utf8');
  const idx = original.indexOf(oldText);
  if (idx < 0) return 'Exact old_text not found; inspect with read_file first.';
  const updated = original.slice(0, idx) + String(newText ?? '') + original.slice(idx + oldText.length);
  fs.writeFileSync(target, updated, 'utf8');
  return `Updated ${filePath}.`;
}

function deleteWorkspaceFile(root, filePath) {
  const target = resolveWorkspacePath(root, filePath, true);
  if (!fs.existsSync(target)) return `File not found: ${filePath}`;
  fs.unlinkSync(target);
  return `Deleted ${filePath}.`;
}

function buildSnapshotFallback(root) {
  const listing = listFiles(root, '', 80);
  const parts = [t('[Workspace Snapshot (read-only fallback)]', '【工作区文件概览（回退只读快照）】'), listing];
  const rootFull = normalizePath(root);
  let budget = 16000;
  for (const line of listing.split('\n')) {
    if (budget <= 0) break;
    const idx = line.lastIndexOf(' (');
    if (idx <= 0) continue;
    const rel = line.slice(0, idx).trim();
    const full = path.join(rootFull, rel);
    if (!fs.existsSync(full)) continue;
    const stat = fs.statSync(full);
    if (stat.size === 0 || stat.size > 24000) continue;
    const excerpt = readWorkspaceFile(root, rel, 1, 120);
    if (excerpt.startsWith('Binary file')) continue;
    const clipped = clip(excerpt, Math.min(3500, budget));
    parts.push('', clipped);
    budget -= clipped.length;
  }
  return parts.join('\n');
}

function toolDefinitions(writing) {
  const fn = (name, description, properties, required = []) => ({
    type: 'function',
    function: { name, description, parameters: { type: 'object', properties, required } },
  });
  const tools = [
    fn('list_files', 'List files inside the workspace directory (read-only).', {
      path: { type: 'string', description: 'Optional relative directory path' },
      max_entries: { type: 'integer', description: 'Max entries (default 120)' },
    }),
    fn('read_file', 'Read a UTF-8 text file inside the workspace (read-only).', {
      path: { type: 'string', description: 'Relative file path' },
      start_line: { type: 'integer', description: '1-based start line' },
      max_lines: { type: 'integer', description: 'Max lines (default 200)' },
    }, ['path']),
    fn('search_text', 'Case-insensitive substring search in workspace files (read-only).', {
      query: { type: 'string', description: 'Search substring' },
      path: { type: 'string', description: 'Optional relative path' },
    }, ['query']),
    fn('git_diff', 'Inspect git status and unstaged git diff (read-only).', {}),
  ];
  if (writing) {
    tools.push(
      fn('write_file', 'Create or overwrite a UTF-8 text file inside the workspace.', {
        path: { type: 'string', description: 'Relative file path' },
        content: { type: 'string', description: 'Full file content' },
      }, ['path', 'content']),
      fn('replace_text', 'Replace an exact substring inside a workspace text file.', {
        path: { type: 'string', description: 'Relative file path' },
        old_text: { type: 'string', description: 'Exact text to replace' },
        new_text: { type: 'string', description: 'Replacement text' },
      }, ['path', 'old_text', 'new_text']),
      fn('delete_file', 'Delete a file inside the workspace.', {
        path: { type: 'string', description: 'Relative file path' },
      }, ['path']),
    );
  }
  return tools;
}

function executeTool(root, writing, name, rawArgs) {
  let args = {};
  if (rawArgs && String(rawArgs).trim()) {
    try { args = JSON.parse(rawArgs); } catch (err) { return `Invalid tool JSON: ${err.message}`; }
  }
  try {
    switch (name) {
      case 'list_files': return listFiles(root, args.path, args.max_entries);
      case 'read_file': return readWorkspaceFile(root, args.path, args.start_line, args.max_lines);
      case 'search_text': return searchText(root, args.query, args.path);
      case 'git_diff': return gitDiff(root);
      case 'write_file': return writing ? writeWorkspaceFile(root, args.path, args.content) : 'Read-only stage: write_file denied.';
      case 'replace_text': return writing ? replaceWorkspaceText(root, args.path, args.old_text, args.new_text) : 'Read-only stage: replace_text denied.';
      case 'delete_file': return writing ? deleteWorkspaceFile(root, args.path) : 'Read-only stage: delete_file denied.';
      default: return `Unknown tool: ${name}`;
    }
  } catch (err) {
    return `Tool failed: ${redact(err.message)}`;
  }
}

export async function invokeDeepSeek({
  stage,
  directory,
  prompt,
  config,
  timeoutMinutes = 45,
  runRemainingMs = 8 * 3600 * 1000,
  onProgress = null,
  signal = null,
  idleLimitMs = null,
}) {
  if (!config?.apiKey || !String(config.apiKey).trim()) {
    throw new Error(t('DeepSeek API Key not configured. Run "cyanhem config set deepseek-key <key>" or set DEEPSEEK_API_KEY.', '未配置 DeepSeek API Key。请运行 cyanhem config set deepseek-key <key> 或设置环境变量 DEEPSEEK_API_KEY。'));
  }
  if (!directory || !fs.existsSync(directory)) {
    throw new Error(t('Project directory is missing or inaccessible.', '项目目录已移动或不可访问。'));
  }

  const apiKey = String(config.apiKey).trim();
  const model = (config.model && String(config.model).trim()) || DEFAULT_DEEPSEEK_MODEL;
  const url = endpoint(config.baseUrl || DEFAULT_DEEPSEEK_URL, '/chat/completions');
  const writing = stage === Stage.Work;
  const startedAt = Date.now();
  const perCallMs = idleLimitMs ?? Math.max(1, timeoutMinutes) * 60 * 1000;

  const overview = clip(listFiles(directory, '', 80), 3500);
  const sysPrompt = writing
    ? t('You are DeepSeek builder. Use the workspace-sandboxed file tools to inspect and edit files strictly within the project directory. Never fabricate edits. Report results concisely.',
      '你是 DeepSeek 协作实施者。你可以通过提供的受限工作区工具读取和修改当前项目目录内的文件，禁止编造未实际修改的结果。完成后严格按要求给出简洁报告。')
    : t('You are DeepSeek read-only architect and reviewer. Use the read-only tools to inspect actual project files and git diff. Never fabricate file contents. Follow the exact output protocol with no extra text or code fences.',
      '你是 DeepSeek 只读架构与审阅专家。你可以调用提供的只读工具检查当前项目文件与 git diff，严禁编造未读取过的文件内容。最终答复必须严格遵守用户提示中的输出协议格式，不加多余文字或代码围栏。');

  const messages = [
    { role: 'system', content: sysPrompt },
    { role: 'user', content: `${prompt}${t('\n\n[Workspace File Overview]\n', '\n\n【当前工作区文件列表（供快速定位）】\n')}${overview}` },
  ];

  const tools = toolDefinitions(writing);
  let useTools = true;

  for (let turn = 0; turn < 24; turn += 1) {
    if (signal?.aborted) { const e = new Error('Aborted'); e.name = 'AbortError'; throw e; }
    const remaining = runRemainingMs - (Date.now() - startedAt);
    if (remaining <= 0) {
      const e = new Error(t('Single-run duration limit reached.', '本次自动协作达到设置的运行时限。'));
      e.name = 'TimeoutError';
      throw e;
    }
    const reqMs = Math.max(3000, Math.min(remaining, perCallMs));
    onProgress?.(t(`DeepSeek (${model}) working (step ${turn + 1})`, `DeepSeek (${model}) 正在处理（第 ${turn + 1} 步）`));

    const payload = { model, messages, ...(useTools ? { tools } : {}) };
    let data;
    try {
      data = await fetchJson('POST', url, apiKey, payload, reqMs, signal);
    } catch (err) {
      if (useTools && turn === 0 && err instanceof HttpStatusError && err.status === 400 && /tool|function/i.test(err.message)) {
        if (writing) {
          throw new Error(t(
            'This DeepSeek model/endpoint does not support tool calling and cannot edit files directly. Switch to deepseek-chat / deepseek-reasoner or use DeepSeek as read-only Guide.',
            '当前 DeepSeek 模型或接口不支持工具调用，无法直接写入项目文件。请切换为 deepseek-chat 或 deepseek-reasoner，或将 DeepSeek 设为只读指导方。',
          ));
        }
        useTools = false;
        messages[1].content = `${prompt}\n\n${buildSnapshotFallback(directory)}`;
        onProgress?.(t('Endpoint does not support tools; retrying with read-only workspace snapshot', '当前接口不支持工具调用，改用只读文件快照重试'));
        continue;
      }
      throw err;
    }

    const msg = data?.choices?.[0]?.message;
    if (!msg) throw new Error(t('Invalid DeepSeek API response: missing message.', 'DeepSeek API 返回格式异常，缺少 message。'));

    const toolCalls = Array.isArray(msg.tool_calls) ? msg.tool_calls : [];
    if (useTools && toolCalls.length > 0) {
      const assistantTurn = {
        role: 'assistant',
        content: msg.content ?? '',
        tool_calls: toolCalls,
      };
      if (msg.reasoning_content !== undefined && msg.reasoning_content !== null) {
        assistantTurn.reasoning_content = String(msg.reasoning_content);
      }
      messages.push(assistantTurn);

      for (const call of toolCalls) {
        if (signal?.aborted) { const e = new Error('Aborted'); e.name = 'AbortError'; throw e; }
        const fnName = call?.function?.name || '';
        const fnArgs = call?.function?.arguments || '';
        onProgress?.(`${t('DeepSeek tool · ', 'DeepSeek 调用工具 · ')}${fnName}`);
        const result = clip(executeTool(directory, writing, fnName, fnArgs), 16000);
        messages.push({ role: 'tool', tool_call_id: call.id || 'tool', content: result });
      }
      continue;
    }

    const content = String(msg.content ?? '').trim();
    if (!content) throw new Error(t('DeepSeek API returned empty text.', 'DeepSeek API 未返回有效文本结果。'));
    if (content.length > 96000) throw new Error(t('DeepSeek response exceeded safe length limit.', 'DeepSeek 输出异常过长，本轮暂不采纳。'));
    return redactKey(content, apiKey).trim();
  }

  throw new Error(t('DeepSeek reached max tool steps (24) for a single stage and paused safely.', 'DeepSeek 单阶段工具调用步数达到上限（24 步），已安全暂停。'));
}
