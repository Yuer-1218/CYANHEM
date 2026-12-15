import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

import { setLang, getLang, LANG_EN, LANG_ZH, isPassCheck } from '../src/i18n.mjs';
import { Store } from '../src/store.mjs';
import { Session, Stage, FormatError } from '../src/workflow.mjs';
import { recallMemory, gitCheckpoint } from '../src/memory.mjs';
import { invokeCli, runVerifyCommand, isQuotaError, redact, findBinary } from '../src/cli-runner.mjs';
import { invokeDeepSeek, testDeepSeekConnection, normalizeBaseUrl } from '../src/deepseek.mjs';
import { runSession } from '../src/engine.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const BIN_PATH = path.join(__dirname, '..', 'bin', 'cyanhem.mjs');

function mkTmp(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), `cyanhem-${prefix}-`));
}

function rmDir(dir) {
  if (dir && fs.existsSync(dir)) fs.rmSync(dir, { recursive: true, force: true });
}

function createMockBin(dir, name, jsSource) {
  const scriptPath = path.join(dir, `${name}.impl.mjs`);
  fs.writeFileSync(scriptPath, jsSource, 'utf8');
  if (process.platform === 'win32') {
    const cmdPath = path.join(dir, `${name}.cmd`);
    fs.writeFileSync(cmdPath, `@echo off\r\n"${process.execPath}" "${scriptPath}" %*\r\n`, 'utf8');
    return cmdPath;
  }
  const shPath = path.join(dir, name);
  fs.writeFileSync(shPath, `#!/usr/bin/env sh\nexec "${process.execPath}" "${scriptPath}" "$@"\n`, { mode: 0o755 });
  fs.chmodSync(shPath, 0o755);
  return shPath;
}

test('English default, Chinese switching, and cross-language session continuity', () => {
  setLang(LANG_EN);
  assert.equal(getLang(), LANG_EN);

  const s = new Session({
    goal: 'Add task status filters',
    directory: os.tmpdir(),
    primary: 'DeepSeek',
    secondary: 'Antigravity',
    focus: ['UI'],
  });
  assert.equal(s.pairLabel(), 'DeepSeek guides Antigravity');
  assert.equal(s.phase(), 'Plan');
  assert.match(s.prompt(), /Respond in English/);
  assert.match(s.prompt(), /Lead Planner \(DeepSeek\)/);

  // Create in Chinese, add note, run verify, then switch to English mid-session
  setLang(LANG_ZH);
  const cross = new Session({
    goal: '跨语言测试',
    directory: os.tmpdir(),
    command: 'echo ok',
  });
  cross.add('你', '任务目标', cross.goal);
  cross.note('中文补充需求');
  cross.beginBatch();
  cross.accept('PLAN\nAC1 | M1 | AGY | 实现 | 验证跨语言\nSTEPS\n实现步骤', 1);
  cross.accept('AGREE\n合理', 1);
  cross.confirmPlan();
  cross.accept('已完成实施', 1);
  cross.verify(0, 'ok', 1);
  assert.equal(isPassCheck(cross.lastCheck), true);

  setLang(LANG_EN);
  assert.equal(cross.next, Stage.Review);
  assert.match(cross.prompt(), /中文补充需求/);
  cross.accept('PASS\nAC1 | OK | Verified after switching to English.', 1);
  assert.equal(cross.next, Stage.Audit);
  cross.accept('PASS\nAC1 | OK | Audit passed.', 1);
  assert.equal(cross.next, Stage.Done);
  assert.match(cross.toMarkdown(), /Pair:/);
});

test('Approval gate, reject/replan, reopen, mid-session toggle, and switchDirectory', () => {
  setLang(LANG_EN);
  const home = mkTmp('approval');
  const otherDir = mkTmp('otherproj');
  try {
    const store = new Store(home);
    const plan = 'PLAN\nAC1 | M1 | CODEX | Data layer | Save records\nAC2 | M2 | AGY | UI view | Render records\nSTEPS\nBuild data then UI.';
    const task = new Session({
      goal: 'Build records module',
      directory: home,
      dynamic: true,
      approvePlan: true,
      deep: true,
      limit: 8,
    });
    task.beginBatch();
    task.accept(plan, 0);
    assert.equal(task.next, Stage.Challenge);
    assert.equal(task.actor(), 'Antigravity');
    task.accept('AGREE\nSolid split.', 0);
    assert.equal(task.next, Stage.Approval);
    assert.equal(task.active, false);
    assert.throws(() => task.beginBatch());

    // Save & reopen stays locked at approval
    store.saveSession(task);
    const reopened = store.loadSessionById(task.id);
    assert.equal(reopened.next, Stage.Approval);
    assert.throws(() => reopened.beginBatch());

    // Trying to disable approval while awaiting approval cannot bypass gate
    reopened.applyApprovalSetting(false);
    assert.equal(reopened.next, Stage.Approval);
    assert.equal(reopened.approvePlan, true);

    // Rejecting via note invalidates plan and cards
    reopened.note('Also export JSON');
    assert.equal(reopened.next, Stage.Plan);
    assert.equal(reopened.cards.length, 0);
    assert.equal(reopened.approvedRevision, -1);
    assert.throws(() => reopened.confirmPlan());

    // Note during active Challenge + interrupt resets to Plan
    reopened.beginBatch();
    reopened.accept(plan, 1);
    assert.equal(reopened.next, Stage.Challenge);
    reopened.note('Add permission check');
    reopened.interrupt('Paused by user');
    assert.equal(reopened.next, Stage.Plan);
    assert.equal(reopened.active, false);

    // Approve, then switch directory clears checkpoints and invalidates approval
    reopened.beginBatch();
    reopened.accept(plan, 2);
    reopened.accept('AGREE\nApproved.', 2);
    reopened.confirmPlan();
    assert.equal(reopened.next, Stage.Work);
    reopened.active = false;
    reopened.points.push('Pre-build · 00-00 · abcdef');
    reopened.baseline = 'abcdef';
    assert.equal(reopened.switchDirectory(reopened.directory), false);
    assert.equal(reopened.switchDirectory(otherDir), true);
    assert.equal(reopened.next, Stage.Plan);
    assert.equal(reopened.approvedRevision, -1);
    assert.equal(reopened.points.length, 0);

    // Enabling approval mid-session transitions safely to Approval without losing M1 progress
    const mid = new Session({ goal: 'Mid toggle', directory: home, dynamic: true, approvePlan: false });
    mid.beginBatch();
    mid.accept(plan, 0);
    mid.accept('AGREE\nGo.', 0);
    mid.accept('Codex built M1', 0);
    mid.accept('PASS\nAC1 | OK | M1 verified', 0);
    assert.equal(mid.current, 2);
    assert.equal(mid.next, Stage.Work);
    mid.active = false;
    mid.applyApprovalSetting(true);
    assert.equal(mid.next, Stage.Approval);
    assert.equal(mid.current, 2);
    assert.equal(mid.cards[0].passed, true);
    mid.confirmPlan();
    mid.beginBatch();
    assert.equal(mid.active, true);
    assert.equal(mid.current, 2);
  } finally {
    rmDir(home);
    rmDir(otherDir);
  }
});

test('Single-worker no-self-review, visual screenshot rule across all reviews, and call budget', () => {
  setLang(LANG_EN);
  const single = new Session({
    goal: 'Build UI dashboard',
    directory: os.tmpdir(),
    dynamic: true,
    approvePlan: false,
    deep: true,
    focus: ['Testing', 'UI'],
  });
  single.beginBatch();
  single.accept('PLAN\nAC1 | M1 | AGY | Frontend | Render dashboard\nSTEPS\nImplement UI.', 0);
  single.accept('AGREE\nOk.', 0);
  assert.match(single.prompt(), /rendered screenshots or visual evidence/);
  single.accept('Done.', 0);
  assert.match(single.prompt(), /actually inspecting rendered screenshots/);
  single.accept('PASS\nAC1 | OK | Checked screenshot.', 0);
  assert.equal(single.next, Stage.Special);
  assert.equal(single.actor(), 'Codex');
  assert.match(single.prompt(), /actually inspecting rendered screenshots/);
  single.accept('PASS\nAC1 | OK | Testing lens ok.', 0);
  assert.equal(single.next, Stage.Special);
  assert.equal(single.actor(), 'Codex'); // Never self-reviews with Antigravity!
  single.accept('PASS\nAC1 | OK | UI lens ok.', 0);
  assert.equal(single.next, Stage.Audit);
  assert.match(single.prompt(), /actually inspecting rendered screenshots/);

  // Call budget independent from round/time limits
  const budgeted = new Session({ goal: 'Budget check', directory: os.tmpdir(), limit: 12, minutes: 480, callBudget: 3 });
  assert.equal(budgeted.budgetExceeded(), false);
  budgeted.recordCall('Codex');
  budgeted.recordCall('Antigravity');
  budgeted.recordCall('DeepSeek');
  assert.equal(budgeted.budgetExceeded(), true);
  assert.equal(budgeted.codexCalls, 1);
  assert.equal(budgeted.agyCalls, 1);
  assert.equal(budgeted.deepSeekCalls, 1);

  // Format validation rejects bad tags, duplicates, contradictions
  const dsPair = new Session({ goal: 'DS pair', directory: os.tmpdir(), primary: 'Codex', secondary: 'DeepSeek', dynamic: true });
  assert.throws(() => dsPair.accept('PLAN\nAC1 | M1 | AGY | Wrong | Should reject unselected AGY\nSTEPS\nStep', 0), FormatError);
});

test('Atomic store backup recovery and secret redaction', () => {
  setLang(LANG_EN);
  const home = mkTmp('store');
  try {
    const store = new Store(home);
    const s = new Session({ goal: 'Persist test', directory: home });
    s.add('You', 'Goal', s.goal);
    store.saveSession(s);
    s.note('Second revision');
    store.saveSession(s);

    const file = path.join(store.sessionsDir, `${s.id}.json`);
    assert.equal(fs.existsSync(`${file}.bak`), true);
    fs.writeFileSync(file, '{corrupt json', 'utf8');

    const recovered = store.listSessions();
    assert.equal(recovered.length, 1);
    assert.equal(recovered[0].goal, 'Persist test');
    assert.match(recovered[0].reason, /restored from latest backup/);
    assert.equal(fs.existsSync(file), true);
    assert.equal(fs.existsSync(`${file}.bak`), true);

    assert.doesNotMatch(redact('sk-1234567890abcdef'), /1234567890/);
    assert.doesNotMatch(redact('Authorization: Bearer super-secret-token'), /super-secret/);
    assert.equal(isQuotaError('HTTP 402 insufficient balance'), true);
    assert.equal(isQuotaError('429 Too Many Requests'), true);
    assert.equal(isQuotaError('SyntaxError: unexpected token'), false);
  } finally {
    rmDir(home);
  }
});

test('Project memory recall, conflict ordering, isolation, and Git checkpoint boundaries', () => {
  setLang(LANG_EN);
  const root = mkTmp('memgit');
  const projA = path.join(root, 'projA');
  const projB = path.join(root, 'projB');
  const subDir = path.join(projA, 'sub');
  const restoredRoot = path.join(root, 'restored');
  fs.mkdirSync(subDir, { recursive: true });
  fs.mkdirSync(projB, { recursive: true });
  try {
    const oldMem = new Session({
      goal: 'Add database storage to task list',
      directory: projA,
      memory: true,
      next: Stage.Done,
      plan: 'Early plan used SQLite text file',
      report: 'Connected SQLite',
      updated: Date.UTC(2026, 11, 10, 9, 0),
    });
    oldMem.add('Codex', 'Rework', 'SQLite lock contention');

    const newMem = new Session({
      goal: 'Migrate task list database storage and index',
      directory: `${projA}${path.sep}`,
      memory: true,
      next: Stage.Done,
      plan: 'Latest plan switched to atomic JSON with in-memory index',
      report: 'Removed SQLite in favor of atomic JSON',
      updated: Date.UTC(2026, 11, 14, 15, 30),
    });
    newMem.add('Antigravity', 'Lens · UI', '✓  AC1   ok\n×  AC2   Empty-state button margin clipped');

    const disabledMem = new Session({
      goal: 'Task list database password',
      directory: projA,
      memory: false,
      next: Stage.Done,
      plan: 'Should never be recalled',
    });
    const otherProj = new Session({
      goal: 'Migrate task list database storage and index',
      directory: projB,
      memory: true,
      next: Stage.Done,
      plan: 'Cross-directory secret',
    });

    const cur = new Session({ goal: 'Optimize task list database storage', directory: projA, memory: true });
    const recalled = recallMemory(cur, [oldMem, newMem, disabledMem, otherProj]);
    assert.match(recalled, /atomic JSON/);
    assert.match(recalled, /SQLite/);
    assert.ok(recalled.indexOf('atomic JSON') < recalled.indexOf('SQLite'));
    assert.match(recalled, /prefer newer timestamps/);
    assert.match(recalled, /Empty-state button margin clipped/);
    assert.doesNotMatch(recalled, /Should never be recalled/);
    assert.doesNotMatch(recalled, /Cross-directory secret/);

    cur.memory = false;
    assert.equal(recallMemory(cur, [oldMem, newMem]), '');
    cur.memory = true;
    cur.directory = projB;
    assert.doesNotMatch(recallMemory(cur, [oldMem, newMem]), /atomic JSON/);

    // Git checkpoints
    const git = findBinary('git');
    assert.ok(git, 'git must be available for checkpoint tests');
    assert.throws(() => gitCheckpoint(projB, cur.id, null, restoredRoot), /not a Git repository/);

    const runGit = (args) => execFileSync(git, args, { cwd: projA, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] }).trim();
    runGit(['init', '-q']);
    runGit(['config', 'user.email', 'test@example.com']);
    runGit(['config', 'user.name', 'Test']);
    fs.writeFileSync(path.join(projA, '.gitignore'), '.env\nsecret.log\n');
    fs.writeFileSync(path.join(projA, 'tracked.txt'), 'v1');
    fs.writeFileSync(path.join(projA, 'staged.txt'), 'staged-v1');
    runGit(['add', '.gitignore', 'tracked.txt']);
    runGit(['commit', '-q', '-m', 'init']);

    runGit(['add', 'staged.txt']);
    fs.writeFileSync(path.join(projA, 'tracked.txt'), 'v2-working');
    fs.writeFileSync(path.join(projA, 'note.txt'), 'untracked-allowed');
    fs.writeFileSync(path.join(projA, '.env'), 'SECRET_KEY=do-not-capture');

    assert.throws(() => gitCheckpoint(subDir, cur.id, null, restoredRoot), /root directory/);

    const indexBefore = fs.readFileSync(path.join(projA, '.git', 'index'));
    const cachedBefore = runGit(['diff', '--cached', '--name-status']);
    const snapHash = gitCheckpoint(projA, cur.id, null, restoredRoot);
    const indexAfter = fs.readFileSync(path.join(projA, '.git', 'index'));
    const cachedAfter = runGit(['diff', '--cached', '--name-status']);
    assert.deepEqual(indexBefore, indexAfter);
    assert.equal(cachedBefore, cachedAfter);

    fs.writeFileSync(path.join(projA, 'tracked.txt'), 'v3-modified');
    fs.unlinkSync(path.join(projA, 'note.txt'));
    const restored = gitCheckpoint(projA, cur.id, snapHash, restoredRoot);
    assert.equal(fs.readFileSync(path.join(restored, 'tracked.txt'), 'utf8'), 'v2-working');
    assert.equal(fs.readFileSync(path.join(restored, 'note.txt'), 'utf8'), 'untracked-allowed');
    assert.equal(fs.existsSync(path.join(restored, '.env')), false);
    assert.equal(fs.readFileSync(path.join(projA, 'tracked.txt'), 'utf8'), 'v3-modified');
    assert.equal(fs.existsSync(path.join(projA, 'note.txt')), false);

    // Cross-session checkpoint restore rejected
    assert.throws(() => gitCheckpoint(projA, '0123456789abcdef0123456789abcdef', snapHash, restoredRoot));
  } finally {
    rmDir(root);
  }
});

test('Cross-platform mock CLI: flags, --model, timeouts, silence timeout, verify, and quota errors', async () => {
  setLang(LANG_EN);
  const binDir = mkTmp('clibin');
  const workDir = mkTmp('cliwork');
  const origPath = process.env.PATH;
  try {
    const codexMock = `
import fs from 'node:fs';
const args = process.argv.slice(2);
const outIdx = args.indexOf('-o');
const outFile = outIdx >= 0 ? args[outIdx + 1] : '';
const modelIdx = args.indexOf('--model');
const model = modelIdx >= 0 ? args[modelIdx + 1] : '';
let stdin = '';
for await (const chunk of process.stdin) stdin += chunk.toString('utf8');
stdin = stdin.trim();
if (stdin === 'quota') { console.error('Error 429: You exceeded your current quota.'); process.exit(1); }
if (stdin === 'silent') { await new Promise((r) => setTimeout(r, 6000)); process.exit(0); }
if (stdin === 'chatty') {
  for (let i = 0; i < 4; i++) { console.error('tick ' + i); await new Promise((r) => setTimeout(r, 110)); }
  fs.writeFileSync(outFile, 'chatty-ok:' + model, 'utf8');
  process.exit(0);
}
fs.writeFileSync(outFile, (args.includes('read-only') ? 'ro' : 'rw') + '|' + model + '|' + stdin, 'utf8');
`;
    const agyMock = `
const args = process.argv.slice(2);
const pIdx = args.indexOf('--print');
const prompt = pIdx >= 0 ? args[pIdx + 1] : '';
const modelIdx = args.indexOf('--model');
const model = modelIdx >= 0 ? args[modelIdx + 1] : '';
if (prompt === 'wait') { await new Promise((r) => setTimeout(r, 6000)); process.exit(0); }
if (prompt === 'quota') { console.error('API rate limit exceeded (429)'); process.exit(1); }
process.stdout.write(prompt + '|' + args.includes('--dangerously-skip-permissions') + '|' + model);
`;
    createMockBin(binDir, 'codex', codexMock);
    createMockBin(binDir, 'agy', agyMock);
    process.env.PATH = `${binDir}${path.delimiter}${origPath}`;

    const roRes = await invokeCli({ stage: Stage.Plan, directory: workDir, prompt: 'hello-utf8-中文', actor: 'Codex', model: 'gpt-5.4' });
    assert.equal(roRes, 'ro|gpt-5.4|hello-utf8-中文');

    const agyRes1 = await invokeCli({ stage: Stage.Work, directory: workDir, prompt: 'build-task', approveTools: true, actor: 'Antigravity', model: 'gemini-3-pro' });
    assert.equal(agyRes1, 'build-task|true|gemini-3-pro');
    const agyRes2 = await invokeCli({ stage: Stage.Work, directory: workDir, prompt: 'build-task', approveTools: false, actor: 'Antigravity' });
    assert.equal(agyRes2, 'build-task|false|');

    // Cancellation
    const ac = new AbortController();
    setTimeout(() => ac.abort(), 250);
    await assert.rejects(() => invokeCli({ stage: Stage.Work, directory: workDir, prompt: 'wait', actor: 'Antigravity', signal: ac.signal }), { name: 'AbortError' });

    // Short run-duration timeout
    await assert.rejects(() => invokeCli({ stage: Stage.Work, directory: workDir, prompt: 'wait', actor: 'Antigravity', runRemainingMs: 250 }), { name: 'TimeoutError' });

    // Silence timeout vs chatty output
    await assert.rejects(
      () => invokeCli({ stage: Stage.Plan, directory: workDir, prompt: 'silent', actor: 'Codex', runRemainingMs: 5000, idleLimitMs: 350 }),
      /no output/,
    );
    const chattyRes = await invokeCli({ stage: Stage.Plan, directory: workDir, prompt: 'chatty', actor: 'Codex', runRemainingMs: 5000, idleLimitMs: 350, model: 'o3' });
    assert.equal(chattyRes, 'chatty-ok:o3');

    // Quota errors
    await assert.rejects(() => invokeCli({ stage: Stage.Plan, directory: workDir, prompt: 'quota', actor: 'Codex' }), (err) => isQuotaError(err.message));
    await assert.rejects(() => invokeCli({ stage: Stage.Work, directory: workDir, prompt: 'quota', actor: 'Antigravity' }), (err) => isQuotaError(err.message));

    // Cross-platform local verification command + timeouts
    const failCmd = process.platform === 'win32' ? "Write-Output 'verify-out'; exit 7" : "echo verify-out; exit 7";
    const vRes = await runVerifyCommand({ directory: workDir, command: failCmd, runRemainingMs: 8000 });
    assert.equal(vRes.exitCode, 7);
    assert.match(vRes.detail, /verify-out/);

    const sleepCmd = process.platform === 'win32' ? 'Start-Sleep -Seconds 5' : 'sleep 5';
    await assert.rejects(() => runVerifyCommand({ directory: workDir, command: sleepCmd, runRemainingMs: 450 }), { name: 'TimeoutError' });
    await assert.rejects(() => runVerifyCommand({ directory: workDir, command: sleepCmd, runRemainingMs: 5000, idleLimitMs: 450 }), /no output/);
  } finally {
    process.env.PATH = origPath;
    rmDir(binDir);
    rmDir(workDir);
  }
});

test('DeepSeek API: /models, reasoning_content tool loop, sandbox blocking, fallback, 402/429, cancel', async () => {
  setLang(LANG_EN);
  const workDir = mkTmp('dswork');
  fs.mkdirSync(path.join(workDir, '.git'), { recursive: true });
  fs.writeFileSync(path.join(workDir, 'app.txt'), 'alpha\nbeta\ngamma\n', 'utf8');
  fs.writeFileSync(path.join(workDir, '.git', 'config'), '[core]\n', 'utf8');

  const secret = 'sk-deepseek-loopback-99887766';
  let mode = 1;
  let turn = 0;
  let sawNoWriteTools = false;
  let sawReasoning = false;
  let sawReadResult = false;
  let sawTraversalBlocked = false;
  let sawGitBlocked = false;
  let sawFallbackSnapshot = false;

  const server = http.createServer(async (req, res) => {
    let body = '';
    for await (const chunk of req) body += chunk.toString('utf8');
    const send = (code, obj) => {
      res.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8' });
      res.end(JSON.stringify(obj));
    };

    if (req.url === '/models') {
      if (req.headers.authorization !== `Bearer ${secret}`) return send(401, { error: `invalid ${secret}` });
      return send(200, { data: [{ id: 'deepseek-reasoner' }, { id: 'deepseek-chat' }] });
    }
    if (mode === 4) return send(402, { error: 'Insufficient Balance' });
    if (mode === 5) return send(429, { error: 'rate limit exceeded' });
    if (mode === 6) {
      await new Promise((r) => setTimeout(r, 4000));
      return send(200, { choices: [{ message: { content: 'late' } }] });
    }

    const parsed = JSON.parse(body);
    if (mode === 1) {
      turn += 1;
      if (turn === 1) {
        sawNoWriteTools = !body.includes('"write_file"') && parsed.tools.length === 4;
        return send(200, {
          choices: [{
            message: {
              role: 'assistant',
              content: '',
              reasoning_content: 'Inspect app.txt before planning',
              tool_calls: [{ id: 'c1', type: 'function', function: { name: 'read_file', arguments: '{"path":"app.txt"}' } }],
            },
          }],
        });
      }
      sawReasoning = body.includes('"reasoning_content":"Inspect app.txt before planning"');
      sawReadResult = body.includes('alpha') && body.includes('beta');
      return send(200, { choices: [{ message: { role: 'assistant', content: 'PLAN\nAC1 | M1 | AGY | UI | Update app\nSTEPS\nEdit app.txt' } }] });
    }
    if (mode === 2) {
      turn += 1;
      if (turn === 1) {
        return send(200, {
          choices: [{
            message: {
              role: 'assistant',
              content: '',
              tool_calls: [
                { id: 'w1', type: 'function', function: { name: 'write_file', arguments: '{"path":"out.txt","content":"hello world"}' } },
                { id: 'w2', type: 'function', function: { name: 'replace_text', arguments: '{"path":"out.txt","old_text":"world","new_text":"deepseek"}' } },
                { id: 'w3', type: 'function', function: { name: 'write_file', arguments: '{"path":"../escape.txt","content":"bad"}' } },
                { id: 'w4', type: 'function', function: { name: 'write_file', arguments: '{"path":".git/config","content":"bad"}' } },
              ],
            },
          }],
        });
      }
      sawTraversalBlocked = body.includes('Path escapes project directory');
      sawGitBlocked = body.includes('Modifying .git directory directly is blocked');
      return send(200, { choices: [{ message: { role: 'assistant', content: 'Updated out.txt safely.' } }] });
    }
    if (mode === 3) {
      turn += 1;
      if (turn === 1) return send(400, { error: 'This model does not support tools' });
      sawFallbackSnapshot = !parsed.tools && body.includes('read-only fallback') && body.includes('alpha');
      return send(200, { choices: [{ message: { role: 'assistant', content: 'PASS\nAC1 | OK | Verified via snapshot.' } }] });
    }
    return send(200, { choices: [{ message: { content: 'ok' } }] });
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();
  const baseUrl = `http://127.0.0.1:${port}`;
  const cfg = { apiKey: secret, baseUrl, model: 'deepseek-reasoner' };

  try {
    assert.throws(() => normalizeBaseUrl('ftp://bad'));
    const conn = await testDeepSeekConnection(cfg);
    assert.match(conn, /Connected/);
    assert.match(conn, /deepseek-reasoner/);

    await assert.rejects(
      () => testDeepSeekConnection({ apiKey: 'sk-wrong', baseUrl }),
      (err) => err.message.includes('401') && !err.message.includes(secret),
    );

    mode = 1; turn = 0;
    const planOut = await invokeDeepSeek({ stage: Stage.Plan, directory: workDir, prompt: 'Plan task', config: cfg });
    assert.ok(planOut.startsWith('PLAN'));
    assert.equal(sawNoWriteTools, true);
    assert.equal(sawReasoning, true);
    assert.equal(sawReadResult, true);

    mode = 2; turn = 0;
    const workOut = await invokeDeepSeek({ stage: Stage.Work, directory: workDir, prompt: 'Edit file', config: cfg });
    assert.match(workOut, /out\.txt/);
    assert.equal(fs.readFileSync(path.join(workDir, 'out.txt'), 'utf8'), 'hello deepseek');
    assert.equal(sawTraversalBlocked, true);
    assert.equal(sawGitBlocked, true);
    assert.equal(fs.existsSync(path.join(path.dirname(workDir), 'escape.txt')), false);

    mode = 3; turn = 0;
    const fbOut = await invokeDeepSeek({ stage: Stage.Review, directory: workDir, prompt: 'Review', config: cfg });
    assert.ok(fbOut.startsWith('PASS'));
    assert.equal(sawFallbackSnapshot, true);

    mode = 3; turn = 0;
    await assert.rejects(() => invokeDeepSeek({ stage: Stage.Work, directory: workDir, prompt: 'Write', config: cfg }), /does not support tool calling/);

    mode = 4;
    await assert.rejects(() => invokeDeepSeek({ stage: Stage.Plan, directory: workDir, prompt: 'bal', config: cfg }), (e) => isQuotaError(e.message));
    mode = 5;
    await assert.rejects(() => invokeDeepSeek({ stage: Stage.Plan, directory: workDir, prompt: 'rate', config: cfg }), (e) => isQuotaError(e.message));

    mode = 6;
    const ac = new AbortController();
    setTimeout(() => ac.abort(), 200);
    await assert.rejects(() => invokeDeepSeek({ stage: Stage.Plan, directory: workDir, prompt: 'slow', config: cfg, signal: ac.signal }), { name: 'AbortError' });
  } finally {
    server.close();
    rmDir(workDir);
  }
});

test('End-to-end A-guides-B orchestration (Codex -> DeepSeek) with verify rework, UI veto, and report isolation', async () => {
  setLang(LANG_EN);
  const home = mkTmp('e2ehome');
  const workDir = mkTmp('e2ework');
  try {
    const store = new Store(home);
    const settings = store.loadSettings();
    const session = new Session({
      directory: workDir,
      goal: 'Add filter and UI empty state',
      primary: 'Codex',
      secondary: 'DeepSeek',
      dynamic: true,
      approvePlan: true,
      deep: true,
      focus: ['UI'],
      command: 'mock-verify',
      limit: 10,
    });
    session.add('You', 'Goal', session.goal);

    let m1Fixed = false;
    let m2Reworked = false;
    let verifyRuns = 0;
    const seenReviews = [];

    const customInvoke = async ({ step, actor, prompt }) => {
      if (step === Stage.Review || step === Stage.Special || step === Stage.Audit) {
        seenReviews.push({ step, actor, hasReport: prompt.includes('SECRET_BUILD_REPORT'), hasPrevEvidence: prompt.includes('SECRET_LENS_EVIDENCE') });
      }
      if (step === Stage.Plan) {
        return prompt.includes('Peer raised objections')
          ? 'PLAN\nAC1 | M1 | DEEPSEEK | Core filter | Keep order\nAC2 | M2 | CODEX | UI state | Empty state + reset\nSTEPS\nM1 DeepSeek, M2 Codex.'
          : 'PLAN\nAC1 | M1 | DEEPSEEK | Core filter | Keep order\nAC2 | M2 | CODEX | UI state | Empty state\nSTEPS\nM1 then M2.';
      }
      if (step === Stage.Challenge) return 'CHANGE\nAdd one-click reset to M2.';
      if (step === Stage.Work && session.current === 1) {
        if (prompt.includes('Fix the failing local test')) m1Fixed = true;
        return 'SECRET_BUILD_REPORT DeepSeek built M1.';
      }
      if (step === Stage.Review && session.current === 1) return 'PASS\nAC1 | OK | Codex verified M1 files.';
      if (step === Stage.Work && session.current === 2) {
        if (prompt.includes('Missing reset button')) m2Reworked = true;
        return 'SECRET_BUILD_REPORT Codex built M2.';
      }
      if (step === Stage.Review && session.current === 2) return 'PASS\nAC2 | OK | DeepSeek verified M2.';
      if (step === Stage.Special) {
        return m2Reworked
          ? 'PASS\nAC1 | OK | SECRET_LENS_EVIDENCE M1 ok\nAC2 | OK | SECRET_LENS_EVIDENCE Screenshot verified'
          : 'REVISE\nAC1 | OK | M1 ok\nAC2 | FIX | Missing reset button in screenshot';
      }
      return 'PASS\nAC1 | OK | Final audit M1 ok\nAC2 | OK | Final audit M2 ok';
    };

    const customVerify = async () => {
      verifyRuns += 1;
      if (!m1Fixed) return { exitCode: 1, detail: 'unit test failed' };
      return { exitCode: 0, detail: 'all tests passed' };
    };

    // Bypass preflight by marking demo=false? Use custom preflight path: run plan->challenge->approval manually via engine with demo=true?
    // Even better: test engine directly with preflight skipped via demo=false? No, preflight checks CLI login unless we have mock PATH.
    // Let's verify using a tiny mock codex + dummy DeepSeek key!
    const binDir = mkTmp('e2ebin');
    const origPath = process.env.PATH;
    try {
      createMockBin(binDir, 'codex', 'process.exit(0);');
      process.env.PATH = `${binDir}${path.delimiter}${origPath}`;
      settings.deepSeekApiKey = 'sk-e2e-dummy-key';

      // Phase 1: runs Plan -> Challenge(CHANGE) -> Plan(Revise) -> pauses at Approval (non-TTY exits cleanly!)
      await runSession(session, store, settings, { autoYes: true, quiet: true, customInvoke, customVerify });
      assert.equal(session.next, Stage.Approval);
      assert.equal(session.calls, 3);

      // Phase 2: approve & finish M1(DeepSeek + verify fail rework) -> M2(Codex) -> Special veto -> rework -> Audit
      session.confirmPlan();
      await runSession(session, store, settings, { autoYes: true, quiet: true, customInvoke, customVerify });
      assert.equal(session.next, Stage.Done);
      assert.equal(session.reworks, 2);
      assert.ok(session.codexCalls > 0 && session.deepSeekCalls > 0 && session.agyCalls === 0);
      assert.ok(verifyRuns >= 3);
      assert.equal(seenReviews.every((r) => !r.hasReport), true);
      assert.equal(seenReviews[seenReviews.length - 1].hasPrevEvidence, false);
    } finally {
      process.env.PATH = origPath;
      rmDir(binDir);
    }
  } finally {
    rmDir(home);
    rmDir(workDir);
  }
});

test('Real CLI executable: version, config, demo (EN & ZH), list, show, note, export', () => {
  const home = mkTmp('clie2e');
  const env = { ...process.env, CYANHEM_HOME: home, NO_COLOR: '1' };
  const run = (args) => execFileSync(process.execPath, [BIN_PATH, ...args], { env, encoding: 'utf8' });
  try {
    assert.match(run(['--version']), /cyanhem 0\.4\.0/);
    assert.match(run(['config', 'set', 'lang', 'zh']), /已保存/);
    assert.match(run(['config', 'set', 'lang', 'en']), /Saved/);
    assert.match(run(['config', 'set', 'guide', 'DeepSeek']), /Saved/);
    assert.match(run(['config', 'get']), /DeepSeek/);

    const demoEn = run(['demo', '--auto-approve']);
    assert.match(demoEn, /HUMAN APPROVAL GATE/);
    assert.match(demoEn, /Independent audit passed/);

    const demoZh = run(['demo', '-a', 'DeepSeek', '-b', 'Antigravity', '--lang', 'zh', '--auto-approve']);
    assert.match(demoZh, /人工审阅节点/);
    assert.match(demoZh, /独立终审通过/);

    const listOut = run(['list']);
    assert.match(listOut, /DeepSeek guides Antigravity/);
    assert.match(listOut, /DONE/);

    const showOut = run(['show']);
    assert.match(showOut, /M1/);
    assert.match(showOut, /M2/);

    const exportOut = run(['export']);
    assert.match(exportOut, /Milestones & Assignments/);

    assert.match(run(['note', 'Add keyboard shortcuts']), /replanning/);
  } finally {
    rmDir(home);
  }
});
