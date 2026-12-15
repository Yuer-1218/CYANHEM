#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { setLang, normalizeLang, normalizeLens, t, roleYou, roleSystem, LENS_KEYS } from '../src/i18n.mjs';
import { Store } from '../src/store.mjs';
import { Session, Stage, normalizeProvider, otherProvider } from '../src/workflow.mjs';
import { recallMemory, gitCheckpoint } from '../src/memory.mjs';
import { findBinary, checkLogin, redact } from '../src/cli-runner.mjs';
import { testDeepSeekConnection, normalizeBaseUrl, DEFAULT_DEEPSEEK_MODEL, DEFAULT_DEEPSEEK_URL } from '../src/deepseek.mjs';
import { runSession } from '../src/engine.mjs';
import { style, header, rule, renderSessionSummary, askLine } from '../src/terminal.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const pkg = JSON.parse(fs.readFileSync(path.join(__dirname, '..', 'package.json'), 'utf8'));

function parseArgs(argv) {
  const positionals = [];
  const flags = {};
  for (let i = 0; i < argv.length; i += 1) {
    const token = argv[i];
    if (token === '--') {
      positionals.push(...argv.slice(i + 1));
      break;
    }
    if (token.startsWith('--')) {
      const eq = token.indexOf('=');
      if (eq > 2) {
        flags[token.slice(2, eq)] = token.slice(eq + 1);
      } else {
        const key = token.slice(2);
        const next = argv[i + 1];
        if (
          ['help', 'version', 'fixed', 'dynamic', 'no-approval', 'no-audit', 'no-memory',
            'checkpoints', 'approve-tools', 'yes', 'auto-approve', 'quiet'].includes(key)
        ) {
          flags[key] = true;
        } else if (next !== undefined && !next.startsWith('-')) {
          flags[key] = next;
          i += 1;
        } else {
          flags[key] = true;
        }
      }
    } else if (token.startsWith('-') && token.length === 2) {
      const shortMap = { a: 'guide', b: 'builder', d: 'dir', o: 'out', h: 'help', v: 'version', y: 'yes' };
      const key = shortMap[token[1]] || token[1];
      if (['help', 'version', 'yes'].includes(key)) {
        flags[key] = true;
      } else if (argv[i + 1] !== undefined) {
        flags[key] = argv[i + 1];
        i += 1;
      }
    } else {
      positionals.push(token);
    }
  }
  return { command: positionals[0] || '', rest: positionals.slice(1), flags };
}

function printHelp() {
  console.log(`
${style.brightCyan(style.bold('CYANHEM'))} v${pkg.version} — ${t('Cross-platform A-guides-B multi-model coding CLI', '跨平台 A 指导 B 多模型协作 CLI')}

${style.bold(t('USAGE', '用法'))}
  cyanhem <command> [options]

${style.bold(t('COMMANDS', '命令'))}
  demo                           ${t('Run offline demo (zero API calls, shows approval & rework)', '运行离线演示（零模型调用，展示审批、换人实施与专项返工）')}
  run "<goal>" [options]         ${t('Start a new A-guides-B collaboration session', '创建并启动新的 A 指导 B 协作会话')}
  resume [session-id]            ${t('Resume latest or specified session (handles pending approval)', '续跑最近或指定会话（支持继续处理待审阅计划）')}
  note [session-id] "<text>"     ${t('Add follow-up requirements and trigger replanning', '追加需求并触发重新规划')}
  list                           ${t('List saved sessions', '查看本机历史会话')}
  show [session-id]              ${t('Inspect milestone tree, criteria, memory & checkpoints', '查看会话进度、里程碑树、项目记忆与检查点')}
  export [session-id] [-o file]  ${t('Export Markdown transcript', '导出 Markdown 协作记录')}
  checkpoints [id] [--restore h] ${t('List or restore Git checkpoints to an isolated folder', '列出或将 Git 检查点恢复到独立目录')}
  config [get|set|test-deepseek] ${t('View/update settings (language, models, DeepSeek API key)', '查看或修改配置（语言、默认模型、DeepSeek API）')}
  doctor                         ${t('Check local Node, codex, agy, git, and DeepSeek readiness', '一键体检本机 Node、codex、agy、git 与 DeepSeek 配置')}

${style.bold(t('RUN OPTIONS', '常用参数'))}
  -a, --guide <provider>        Codex | Antigravity | DeepSeek (Model A)
  -b, --builder <provider>      Codex | Antigravity | DeepSeek (Model B)
  -d, --dir <path>              ${t('Workspace directory (default: current directory)', '工作目录（默认当前目录）')}
  --fixed / --dynamic           ${t('Fixed A-guides-B vs dynamic milestone split (default: dynamic)', '固定由 B 实施或 A/B 动态里程碑分工（默认 dynamic）')}
  --verify "<cmd>"              ${t('Local test command (/bin/sh on Linux/macOS, PowerShell on Win)', '本地验证命令（Linux/macOS 用 /bin/sh，Windows 用 PowerShell）')}
  --lenses <csv>                ${LENS_KEYS.join(',')}
  --no-approval                 ${t('Skip human approval gate after peer challenge', '跳过方案评议后的人工审阅暂停')}
  --no-audit                    ${t('Disable independent final audit', '关闭独立终审')}
  --no-memory                   ${t('Disable planning-stage project memory recall', '关闭规划阶段项目记忆')}
  --checkpoints                 ${t('Enable local Git checkpoints (captures non-ignored files)', '开启本地 Git 检查点（注意：会包含未忽略新文件）')}
  --minutes <1-1440>            ${t('Single-run time limit in minutes (default: 480)', '单次运行时限，分钟（默认 480）')}
  --rounds <1-24>               ${t('Batch round limit (default: 12)', '每批最大轮数（默认 12）')}
  --idle <5-240>                ${t('Idle silence timeout in minutes (default: 45)', '静默无输出超时，分钟（默认 45）')}
  --budget <0-500>              ${t('Total model call budget (0 = unlimited)', '总调用次数预算（0 为不限）')}
  --codex-model <id>            ${t('Optional --model passed to codex CLI', '透传给 codex CLI 的可选 --model')}
  --agy-model <id>              ${t('Optional --model passed to agy CLI', '透传给 agy CLI 的可选 --model')}
  --deepseek-model <id>         ${t('DeepSeek model (default: deepseek-reasoner)', 'DeepSeek 模型（默认 deepseek-reasoner）')}
  --approve-tools               ${t('Pass --dangerously-skip-permissions to agy (elevated risk)', '开启 agy 全工具自动批准（高权限）')}
  --lang <en|zh>                ${t('Override output language (English default / 简体中文)', '指定界面语言（默认英文 en / 简体中文 zh）')}
  -y, --yes                     ${t('Skip pre-run confirmation prompt', '跳过启动前确认提示')}

${style.bold(t('EXAMPLES', '示例'))}
  cyanhem demo
  cyanhem doctor
  cyanhem config set lang zh
  cyanhem config set deepseek-key sk-... && cyanhem config test-deepseek
  cyanhem run "Add status filters with empty state" -a DeepSeek -b Antigravity --verify "npm test" --lenses ui,regression
`);
}

function resolvePair(flags, settings) {
  let guide = flags.guide ? normalizeProvider(flags.guide) : settings.guide;
  if (!guide) throw new Error(t(`Unknown guide provider "${flags.guide}". Use Codex, Antigravity, or DeepSeek.`, `未知的指导方 "${flags.guide}"，可选 Codex / Antigravity / DeepSeek。`));
  let builder = flags.builder ? normalizeProvider(flags.builder) : settings.builder;
  if (!builder) throw new Error(t(`Unknown builder provider "${flags.builder}". Use Codex, Antigravity, or DeepSeek.`, `未知的执行方 "${flags.builder}"，可选 Codex / Antigravity / DeepSeek。`));
  if (guide === builder) {
    builder = otherProvider(guide);
  }
  return { guide, builder };
}

function parseLenses(raw) {
  if (!raw || raw === true) return [];
  const out = [];
  for (const part of String(raw).split(',')) {
    const norm = normalizeLens(part);
    if (!norm) throw new Error(t(`Unknown review lens "${part}". Valid: ${LENS_KEYS.join(', ')}`, `未知的专项复核维度 "${part}"，可选：${LENS_KEYS.join(', ')}`));
    if (!out.includes(norm)) out.push(norm);
  }
  return out;
}

async function cmdDoctor(store, settings) {
  header(t('Environment Check', '环境体检'), `Node ${process.version} · ${process.platform}/${process.arch} · Home: ${store.home}`);
  const check = async (name, fn) => {
    try {
      const detail = await fn();
      console.log(`  ${style.green('✓')} ${style.bold(name.padEnd(14))} ${detail}`);
    } catch (err) {
      console.log(`  ${style.yellow('!')} ${style.bold(name.padEnd(14))} ${style.dim(redact(err.message))}`);
    }
  };
  await check('Codex CLI', async () => {
    const bin = findBinary('codex');
    if (!bin) throw new Error(t('Not found on PATH', '未在 PATH 中找到'));
    const status = await checkLogin('codex');
    return `${status}  (${bin})`;
  });
  await check('Antigravity', async () => {
    const bin = findBinary('agy');
    if (!bin) throw new Error(t('Not found on PATH', '未在 PATH 中找到'));
    const status = await checkLogin('agy');
    return `${status}  (${bin})`;
  });
  await check('DeepSeek API', async () => {
    const key = store.resolveDeepSeekKey(settings);
    const src = settings.deepSeekApiKey ? t('saved in settings.json', '已存于 settings.json') : process.env.DEEPSEEK_API_KEY ? 'DEEPSEEK_API_KEY env' : '';
    if (!key) throw new Error(t('API key not configured (optional unless using DeepSeek)', '未配置 API Key（仅在使用 DeepSeek 时需要）'));
    return `${t('Configured', '已配置')} (${src}) · ${settings.deepSeekBaseUrl} · ${settings.deepSeekModel}`;
  });
  await check('Git', async () => {
    const bin = findBinary('git');
    if (!bin) throw new Error(t('Not found (optional — required for Git checkpoints)', '未找到（仅 Git 检查点功能需要）'));
    return bin;
  });
  console.log('');
}

async function cmdConfig(rest, store, settings) {
  const action = (rest[0] || 'get').toLowerCase();
  if (action === 'test-deepseek') {
    const key = store.resolveDeepSeekKey(settings);
    const result = await testDeepSeekConnection({ apiKey: key, baseUrl: settings.deepSeekBaseUrl });
    console.log(style.green(`✓ ${result}`));
    return;
  }
  if (action === 'set') {
    const key = (rest[1] || '').toLowerCase();
    const val = rest.slice(2).join(' ').trim();
    if (!key) throw new Error(t('Usage: cyanhem config set <key> <value>', '用法：cyanhem config set <键> <值>'));
    const parseBool = (v) => v === 'true' || v === '1' || v === 'yes' || v === 'on';
    const parseIntRange = (v, min, max) => {
      const n = Number.parseInt(v, 10);
      if (!Number.isFinite(n) || n < min || n > max) throw new Error(t(`Value must be an integer between ${min} and ${max}.`, `数值须为 ${min} 到 ${max} 之间的整数。`));
      return n;
    };
    switch (key) {
      case 'lang': settings.lang = normalizeLang(val); setLang(settings.lang); break;
      case 'guide': {
        const p = normalizeProvider(val);
        if (!p) throw new Error('Use Codex, Antigravity, or DeepSeek.');
        settings.guide = p;
        if (settings.builder === p) settings.builder = otherProvider(p);
        break;
      }
      case 'builder': {
        const p = normalizeProvider(val);
        if (!p) throw new Error('Use Codex, Antigravity, or DeepSeek.');
        settings.builder = p;
        if (settings.guide === p) settings.guide = otherProvider(p);
        break;
      }
      case 'dynamic': settings.dynamic = parseBool(val); break;
      case 'approval': case 'approve-plan': settings.approvePlan = parseBool(val); break;
      case 'audit': case 'deep': settings.deep = parseBool(val); break;
      case 'memory': settings.memory = parseBool(val); break;
      case 'checkpoints': case 'snapshots': settings.snapshots = parseBool(val); break;
      case 'approve-tools': settings.approveTools = parseBool(val); break;
      case 'rounds': case 'limit': settings.limit = parseIntRange(val, 1, 24); break;
      case 'idle': case 'timeout': settings.timeout = parseIntRange(val, 5, 240); break;
      case 'minutes': settings.minutes = parseIntRange(val, 1, 1440); break;
      case 'budget': case 'call-budget': settings.callBudget = parseIntRange(val, 0, 500); break;
      case 'codex-model': settings.codexModel = val; break;
      case 'agy-model': settings.agyModel = val; break;
      case 'deepseek-model': settings.deepSeekModel = val || DEFAULT_DEEPSEEK_MODEL; break;
      case 'deepseek-url': settings.deepSeekBaseUrl = normalizeBaseUrl(val || DEFAULT_DEEPSEEK_URL); break;
      case 'deepseek-key': settings.deepSeekApiKey = val === 'clear' || val === 'none' ? '' : val; break;
      default:
        throw new Error(t(`Unknown config key "${key}".`, `未知配置项 "${key}"。`));
    }
    store.saveSettings(settings);
    console.log(style.green(`✓ ${t('Saved', '已保存')} ${key}${key === 'deepseek-key' ? (settings.deepSeekApiKey ? ' = [REDACTED]' : ' (cleared)') : ` = ${val}`}`));
    return;
  }

  header(t('Configuration', '当前配置'), store.settingsPath);
  const view = {
    ...settings,
    deepSeekApiKey: settings.deepSeekApiKey
      ? '[SET in settings.json]'
      : process.env.DEEPSEEK_API_KEY ? '[SET via DEEPSEEK_API_KEY env]' : '(not set)',
  };
  for (const [k, v] of Object.entries(view)) {
    console.log(`  ${style.cyan(k.padEnd(18))} ${v}`);
  }
  console.log('');
}

async function main() {
  const { command, rest, flags } = parseArgs(process.argv.slice(2));
  const store = new Store(flags.home);
  const settings = store.loadSettings();
  setLang(flags.lang ? normalizeLang(flags.lang) : settings.lang);

  if (flags.version || command === 'version') {
    console.log(`cyanhem ${pkg.version}`);
    return;
  }
  if (flags.help || !command || command === 'help') {
    printHelp();
    return;
  }

  if (command === 'doctor') {
    await cmdDoctor(store, settings);
    return;
  }

  if (command === 'config') {
    await cmdConfig(rest, store, settings);
    return;
  }

  if (command === 'list') {
    const sessions = store.listSessions();
    header(t('Saved Sessions', '历史会话'), `${sessions.length} ${t('total', '条记录')}`);
    if (sessions.length === 0) {
      console.log(style.dim(t('  No sessions yet. Try "cyanhem demo" or "cyanhem run <goal>".', '  暂无会话记录。可先运行 cyanhem demo 或 cyanhem run "<目标>"。')));
      return;
    }
    for (const s of sessions) {
      const badge = s.next === Stage.Done ? style.green('DONE') : s.next === Stage.Approval ? style.brightCyan('APPROVAL') : style.yellow(s.next.toUpperCase());
      console.log(`  ${style.bold(s.id.slice(0, 8))}  ${badge.padEnd(18)}  ${s.pairLabel().padEnd(26)}  ${s.progress().padEnd(12)}  ${s.title()}`);
    }
    console.log('');
    return;
  }

  if (command === 'show') {
    const session = store.loadSessionById(rest[0]);
    if (!session) throw new Error(t('Session not found.', '未找到指定会话。'));
    header(session.title(), session.directory);
    renderSessionSummary(session);
    const mem = recallMemory(session, store.listSessions());
    if (mem) {
      console.log('');
      console.log(style.dim(mem.trim()));
    }
    if (session.points.length > 0) {
      console.log('');
      console.log(style.cyan(t('Git Checkpoints:', '本地 Git 检查点：')));
      for (const p of session.points) console.log(`  · ${p}`);
    }
    console.log('');
    return;
  }

  if (command === 'export') {
    const session = store.loadSessionById(rest[0]);
    if (!session) throw new Error(t('Session not found.', '未找到指定会话。'));
    const md = session.toMarkdown();
    if (flags.out) {
      const target = path.resolve(flags.out);
      fs.writeFileSync(target, md, 'utf8');
      console.log(style.green(`✓ ${t('Exported to', '已导出至')} ${target}`));
    } else {
      process.stdout.write(md);
    }
    return;
  }

  if (command === 'checkpoints') {
    const session = store.loadSessionById(rest[0]);
    if (!session) throw new Error(t('Session not found.', '未找到指定会话。'));
    if (flags.restore) {
      const folder = gitCheckpoint(session.directory, session.id, flags.restore, store.restoredDir);
      console.log(style.green(`✓ ${t('Restored isolated copy (workspace untouched):', '已恢复至独立副本目录（原项目未改动）：')} ${folder}`));
      return;
    }
    header(t('Git Checkpoints', '本地 Git 检查点'), `${session.id.slice(0, 8)} · ${session.directory}`);
    if (session.points.length === 0) {
      console.log(style.dim(t('  No checkpoints saved for this session.', '  当前会话暂无 Git 检查点。')));
      return;
    }
    for (const p of session.points) console.log(`  · ${p}`);
    console.log('');
    console.log(style.dim(t('Restore copy: cyanhem checkpoints <id> --restore <hash>', '恢复副本：cyanhem checkpoints <会话编号> --restore <哈希>')));
    return;
  }

  if (command === 'note') {
    let targetId = '';
    let noteText = '';
    if (rest.length >= 2) {
      targetId = rest[0];
      noteText = rest.slice(1).join(' ');
    } else if (rest.length === 1) {
      noteText = rest[0];
    }
    if (!noteText.trim()) throw new Error(t('Usage: cyanhem note [session-id] "<feedback>"', '用法：cyanhem note [会话编号] "<补充意见>"'));
    const session = store.loadSessionById(targetId);
    if (!session) throw new Error(t('Session not found.', '未找到会话。'));
    session.note(noteText);
    store.saveSession(session);
    console.log(style.green(`✓ ${t('Note added; session queued for replanning:', '已追加补充并重置为重新规划：')} ${session.id.slice(0, 8)}`));
    return;
  }

  if (command === 'demo') {
    const { guide, builder } = resolvePair(flags, settings);
    const session = new Session({
      directory: store.home,
      goal: t('Demo · Add status filters to task list', '演示 · 为任务列表增加状态筛选'),
      primary: guide,
      secondary: builder,
      dynamic: !flags.fixed,
      approvePlan: !flags['no-approval'],
      deep: !flags['no-audit'],
      memory: false,
      snapshots: false,
      demo: true,
      limit: 6,
      minutes: 30,
      focus: ['UI'],
    });
    session.add(roleYou(), t('Goal', '任务目标'), session.goal);
    session.add(roleSystem(), t('Demo Mode', '演示模式'), t(
      `Offline simulation (${session.pairLabel()}) — zero API calls, zero file edits.`,
      `离线模拟（${session.pairLabel()}）— 零模型调用，不修改任何文件。`,
    ));
    store.saveSession(session);
    header(t('Offline Demo', '离线演示'), `${session.pairLabel()} · ${t('Zero model calls · Zero workspace edits', '零模型调用 · 不改文件')}`);
    await runSession(session, store, settings, {
      autoYes: true,
      autoApprove: Boolean(flags['auto-approve']),
      demoDelayMs: flags['auto-approve'] ? 40 : 280,
      quiet: Boolean(flags.quiet),
    });
    return;
  }

  if (command === 'run' || command === 'start') {
    let goal = rest.join(' ').trim();
    if (!goal && process.stdin.isTTY) {
      goal = await askLine(t('Goal & acceptance criteria: ', '请输入任务目标与验收标准：'));
    }
    if (!goal) throw new Error(t('Please provide a goal: cyanhem run "<goal>"', '请提供任务目标：cyanhem run "<目标>"'));

    const { guide, builder } = resolvePair(flags, settings);
    const directory = path.resolve(flags.dir || process.cwd());
    const lenses = parseLenses(flags.lenses);
    const intOpt = (raw, min, max, fallback) => {
      if (raw === undefined) return fallback;
      const n = Number.parseInt(String(raw), 10);
      if (!Number.isFinite(n) || n < min || n > max) throw new Error(t(`Option must be between ${min} and ${max}.`, `参数须在 ${min} 至 ${max} 之间。`));
      return n;
    };

    const session = new Session({
      directory,
      goal,
      primary: guide,
      secondary: builder,
      dynamic: flags.fixed ? false : (flags.dynamic ? true : settings.dynamic),
      approvePlan: flags['no-approval'] ? false : settings.approvePlan,
      deep: flags['no-audit'] ? false : settings.deep,
      memory: flags['no-memory'] ? false : settings.memory,
      snapshots: flags.checkpoints ? true : settings.snapshots,
      approveTools: flags['approve-tools'] ? true : settings.approveTools,
      command: flags.verify ? String(flags.verify).trim() : '',
      preferences: flags.preferences ? String(flags.preferences).trim() : '',
      focus: lenses,
      limit: intOpt(flags.rounds, 1, 24, settings.limit),
      timeout: intOpt(flags.idle, 5, 240, settings.timeout),
      minutes: intOpt(flags.minutes, 1, 1440, settings.minutes),
      callBudget: intOpt(flags.budget, 0, 500, settings.callBudget),
      codexModel: flags['codex-model'] ? String(flags['codex-model']).trim() : settings.codexModel,
      agyModel: flags['agy-model'] ? String(flags['agy-model']).trim() : settings.agyModel,
      deepSeekModel: flags['deepseek-model'] ? String(flags['deepseek-model']).trim() : settings.deepSeekModel,
    });
    session.add(roleYou(), t('Goal', '任务目标'), session.goal);
    store.saveSession(session);
    header(session.title(), `${session.pairLabel()} · ${session.directory}`);
    await runSession(session, store, settings, { autoYes: Boolean(flags.yes), quiet: Boolean(flags.quiet) });
    return;
  }

  if (command === 'resume') {
    const session = store.loadSessionById(rest[0]);
    if (!session) throw new Error(t('No saved session found to resume.', '未找到可继续的会话。'));
    if (flags.dir) {
      if (session.switchDirectory(flags.dir)) store.saveSession(session);
    }
    header(t('Resume Session', '继续协作'), `${session.id.slice(0, 8)} · ${session.pairLabel()} · ${session.directory}`);
    await runSession(session, store, settings, {
      autoYes: Boolean(flags.yes),
      autoApprove: Boolean(flags['auto-approve']),
      quiet: Boolean(flags.quiet),
    });
    return;
  }

  throw new Error(t(`Unknown command "${command}". Run "cyanhem --help" for usage.`, `未知命令 "${command}"，请运行 cyanhem --help 查看用法。`));
}

main().catch((err) => {
  console.error(style.red(`Error: ${redact(err?.message || String(err))}`));
  process.exitCode = 1;
});
