import fs from 'node:fs';
import { t, roleSystem } from './i18n.mjs';
import { Stage, FormatError, clip } from './workflow.mjs';
import { recallMemory, gitCheckpoint } from './memory.mjs';
import { checkLogin, isSignedIn, invokeCli, runVerifyCommand, demoReply, isQuotaError, redact } from './cli-runner.mjs';
import { invokeDeepSeek, normalizeBaseUrl } from './deepseek.mjs';
import { style, roleColor, rule, formatDuration, askLine } from './terminal.mjs';

export async function preflightCheck(session, store, settings) {
  if (session.demo) return;
  if (!fs.existsSync(session.directory)) {
    throw new Error(t(`Project folder does not exist: ${session.directory}`, `项目文件夹不存在：${session.directory}`));
  }
  const providers = session.participants();
  if (providers.includes('DeepSeek')) {
    const key = store.resolveDeepSeekKey(settings);
    if (!key) {
      throw new Error(t(
        'DeepSeek is selected, but no API key is set. Run "cyanhem config set deepseek-key <key>" or export DEEPSEEK_API_KEY.',
        '本次协作包含 DeepSeek，但尚未配置 API Key。请运行 cyanhem config set deepseek-key <key> 或配置环境变量 DEEPSEEK_API_KEY。',
      ));
    }
    normalizeBaseUrl(settings.deepSeekBaseUrl);
  }
  for (const tool of [['Codex', 'codex'], ['Antigravity', 'agy']]) {
    if (!providers.includes(tool[0])) continue;
    const status = await checkLogin(tool[1]);
    if (!isSignedIn(status)) {
      throw new Error(`${tool[0]}: ${status}`);
    }
  }
}

export async function confirmConsent(session, settings, { autoYes = false } = {}) {
  if (session.demo || autoYes) return true;
  const providers = session.participants();
  console.log('');
  console.log(style.yellow(style.bold(t('Pre-Run Confirmation', '启动前确认'))));
  console.log(`  ${t('Workspace:', '工作目录：')} ${session.directory}`);
  console.log(`  ${t('Models:', '协作组合：')} ${session.displayActor(session.lead())}${t(' guides ', ' 指导 ')}${session.displayActor(session.partner())} (${session.dynamic ? t('dynamic split', '动态分工') : t('fixed roles', '固定分工')})`);
  console.log(`  ${t('Limits:', '边界限制：')} ${session.limit} ${t('rounds/batch', '轮/批')} · ${session.clockLimit()} · ${t('idle', '静默')} ${session.timeout}m${session.callBudget > 0 ? ` · ${t('budget', '预算')} ${session.callBudget}` : ''}`);
  if (providers.includes('DeepSeek')) {
    console.log(`  ${t('DeepSeek API:', 'DeepSeek API：')} ${settings.deepSeekBaseUrl} (${session.deepSeekModel || settings.deepSeekModel}) — ${t('workspace-sandboxed tools', '工作区受限工具')}`);
  }
  if (providers.includes('Antigravity')) {
    console.log(`  Antigravity: ${session.approveTools
      ? style.red(t('FULL AUTO-APPROVE (--dangerously-skip-permissions) — runs with current user permissions!', '全工具自动批准（高权限，操作范围不限于工作目录）！'))
      : t('accept-edits mode (unapproved shell commands pause safely)', 'accept-edits 模式（未授权终端命令会安全暂停）')}`);
  }
  if (session.command) {
    console.log(`  ${t('Local verify:', '本地验证：')} ${session.command}`);
  }
  if (session.snapshots) {
    console.log(style.yellow(`  ${t('Git checkpoints:', 'Git 检查点提醒：')} ${t('Captures tracked + untracked non-ignored files. Ensure no unignored secrets exist.', '会保存已跟踪文件及所有未被 .gitignore 忽略的新文件，启用前请确认不含未忽略密钥或隐私文件。')}`));
  }
  console.log('');
  if (!process.stdin.isTTY) {
    throw new Error(t('Non-interactive terminal: pass --yes to confirm starting a real collaboration.', '非交互终端：启动真实协作请显式传入 --yes 确认。'));
  }
  const ans = (await askLine(t('Start collaboration? [y/N]: ', '确认开始协作？[y/N]: '))).toLowerCase();
  return ans === 'y' || ans === 'yes';
}

async function handleApprovalPrompt(session, store, { autoApprove = false } = {}) {
  console.log('');
  console.log(rule('═'));
  console.log(style.brightCyan(style.bold(t('HUMAN APPROVAL GATE  ·  Clock Paused · Zero Model Calls', '人工审阅节点  ·  已停表 · 等待期间零模型调用'))));
  console.log(rule());
  console.log(session.tree());
  console.log('');
  console.log(style.dim(t('Steps:', '实施步骤：')));
  console.log(session.plan);
  console.log(rule('═'));

  if (autoApprove) {
    console.log(style.green(t('Auto-approving demo plan (--auto-approve).', '已按 --auto-approve 自动批准演示计划。')));
    session.confirmPlan();
    store.saveSession(session);
    return 'approved';
  }
  if (!process.stdin.isTTY) {
    console.log(style.yellow(t(
      `Session paused awaiting approval. Resume interactively with: cyanhem resume ${session.id.slice(0, 8)}`,
      `会话已停在人工审阅。请在交互终端运行：cyanhem resume ${session.id.slice(0, 8)}`,
    )));
    return 'quit';
  }
  while (true) {
    const choice = (await askLine(t('[A]pprove & Build / [R]equest Changes / [Q]uit: ', '[A] 批准并实施 / [R] 退回修改 / [Q] 退出等待: '))).toLowerCase();
    if (choice === 'a' || choice === 'approve' || choice === 'y') {
      session.confirmPlan();
      store.saveSession(session);
      return 'approved';
    }
    if (choice === 'r' || choice === 'revise' || choice === 'change') {
      const feedback = await askLine(t('Enter revision feedback: ', '请输入修改意见：'));
      if (!feedback) {
        console.log(style.yellow(t('Feedback cannot be empty.', '修改意见不能为空。')));
        continue;
      }
      session.note(feedback);
      store.saveSession(session);
      return 'revised';
    }
    if (choice === 'q' || choice === 'quit' || choice === '') {
      console.log(style.dim(t(`Saved at approval gate. Resume anytime with: cyanhem resume ${session.id.slice(0, 8)}`, `已保存在审阅节点。随时可运行：cyanhem resume ${session.id.slice(0, 8)}`)));
      return 'quit';
    }
  }
}

export async function runSession(session, store, settings, options = {}) {
  const {
    autoYes = false,
    autoApprove = false,
    demoDelayMs = 240,
    quiet = false,
    customInvoke = null,
    customVerify = null,
  } = options;

  const log = (...args) => { if (!quiet) console.log(...args); };

  if (session.next === Stage.Done) {
    log(style.green(t('Session is already complete.', '该会话已完成全部验收。')));
    return session;
  }

  await preflightCheck(session, store, settings);

  if (session.next === Stage.Approval) {
    const decision = await handleApprovalPrompt(session, store, { autoApprove: autoApprove && session.demo });
    if (decision === 'quit') return session;
  }

  const consented = await confirmConsent(session, settings, { autoYes });
  if (!consented) {
    log(style.dim(t('Canceled before starting.', '已取消启动。')));
    return session;
  }

  while (session.next !== Stage.Done) {
    if (session.next === Stage.Approval) {
      const decision = await handleApprovalPrompt(session, store, { autoApprove: autoApprove && session.demo });
      if (decision === 'quit') return session;
    }

    session.beginBatch();
    store.saveSession(session);

    const startedAt = Date.now();
    const controller = new AbortController();
    let sigintCaught = false;
    const onSigInt = () => {
      if (sigintCaught) return;
      sigintCaught = true;
      log(style.yellow(t('\nPausing safely and saving session state...', '\n正在安全暂停并保存会话状态...')));
      controller.abort();
    };
    process.on('SIGINT', onSigInt);

    let formatRetries = 0;
    try {
      while (session.active && session.next !== Stage.Done && session.round <= session.lastRound()) {
        if (controller.signal.aborted) {
          const e = new Error('Aborted'); e.name = 'AbortError'; throw e;
        }
        let remainingMs = session.budgetMs() - (Date.now() - startedAt);
        if (remainingMs <= 0) {
          const e = new Error(t('Single-run duration limit reached.', '自动协作达到单次运行上限。'));
          e.name = 'TimeoutError';
          throw e;
        }

        const step = session.next;
        const revision = session.revision;

        if (step === Stage.Verify) {
          if (session.demo) throw new Error(t('Demo mode cannot execute local commands.', '演示不允许执行本地命令。'));
          log(`${style.yellow('▶')} ${t('Local Verify:', '本地验证：')} ${style.dim(session.command)}`);
          session.log(`Verify · ${session.command}`);
          store.saveSession(session);
          const verifyFn = customVerify || runVerifyCommand;
          const res = await verifyFn({
            directory: session.directory,
            command: session.command,
            runRemainingMs: remainingMs,
            idleLimitMs: Math.max(1, session.timeout) * 60 * 1000,
            signal: controller.signal,
          });
          session.verify(res.exitCode, res.detail, revision);
          log(res.exitCode === 0
            ? style.green(`  ✓ ${t('Verification passed (exit 0)', '本地验证通过（退出码 0）')}`)
            : style.red(`  × ${t(`Verification failed (exit ${res.exitCode}) — triggering rework`, `本地验证失败（退出码 ${res.exitCode}）— 触发返工`)}`));
          store.saveSession(session);
          continue;
        }

        if (step === Stage.Work && session.approvePlan && session.approvedRevision !== revision) {
          if (session.plannedRevision === revision && session.cards.length > 0) {
            session.next = Stage.Approval;
            session.pause(t('Waiting for your review of the plan and assignments.', '等待你审阅计划和分工。'));
            break;
          }
          session.replan();
          continue;
        }

        if (session.budgetExceeded()) {
          session.pause(t(
            `Total call budget reached (${session.calls} / ${session.callBudget}). Raise call budget in config to continue.`,
            `已达到本会话总调用预算（${session.calls} / ${session.callBudget} 次）。可在配置中调高预算后继续。`,
          ));
          break;
        }

        if (session.snapshots && step === Stage.Work && !session.baseline) {
          try {
            const hash = gitCheckpoint(session.directory, session.id, null, store.restoredDir);
            session.baseline = hash;
            const label = t('Pre-build', '实施前');
            session.points.push(`${label} · ${new Date().toISOString().slice(5, 16).replace('T', ' ')} · ${hash}`);
            session.add(roleSystem(), t('Git Checkpoint', 'Git 检查点'), `${label} · ${hash.slice(0, 12)}`);
            log(style.dim(`  ⚑ ${t('Git checkpoint saved:', '已保存 Git 检查点：')} ${label} (${hash.slice(0, 12)})`));
          } catch (err) {
            session.add(roleSystem(), t('Checkpoint Failed', '检查点失败'), redact(err.message));
            session.snapshots = false;
            session.pause(t('Git checkpoints unavailable; continuing without snapshots.', 'Git 检查点不可用，继续将不再生成快照。'));
            break;
          }
          remainingMs = session.budgetMs() - (Date.now() - startedAt);
          if (remainingMs <= 0) {
            const e = new Error(t('Single-run duration limit reached.', '已达到本次时限。'));
            e.name = 'TimeoutError';
            throw e;
          }
        }

        const actor = session.actor();
        const phaseName = session.phase();
        const milestone = session.current;
        let prompt = session.prompt();
        if (step === Stage.Plan && session.memory) {
          prompt += recallMemory(session, store.listSessions());
        }

        session.recordCall(actor);
        session.log(`${actor} · ${phaseName}`);
        store.saveSession(session);
        log(`\n${style.cyan('●')} ${roleColor(actor)}  ${style.bold(phaseName)}  ${style.dim(`(Round ${session.round} · M${milestone})`)}`);

        const onProgress = (line) => {
          session.log(line);
          log(style.dim(`    ${line}`));
        };

        let reply;
        if (customInvoke) {
          reply = await customInvoke({ session, step, actor, prompt, remainingMs, signal: controller.signal, onProgress });
        } else if (session.demo) {
          reply = await demoReply(session, step, controller.signal, demoDelayMs);
        } else if (actor === 'DeepSeek') {
          reply = await invokeDeepSeek({
            stage: step,
            directory: session.directory,
            prompt,
            config: {
              apiKey: store.resolveDeepSeekKey(settings),
              baseUrl: settings.deepSeekBaseUrl,
              model: session.deepSeekModel || settings.deepSeekModel,
            },
            timeoutMinutes: session.timeout,
            runRemainingMs: remainingMs,
            onProgress,
            signal: controller.signal,
          });
        } else {
          reply = await invokeCli({
            stage: step,
            directory: session.directory,
            prompt,
            timeoutMinutes: session.timeout,
            runRemainingMs: remainingMs,
            approveTools: session.approveTools,
            onProgress,
            signal: controller.signal,
            actor,
            model: session.modelOf(actor),
          });
        }

        try {
          session.accept(reply, revision);
        } catch (err) {
          if (err instanceof FormatError && step !== Stage.Work) {
            formatRetries += 1;
            if (formatRetries >= 2) {
              session.interrupt(t('Model failed protocol format twice consecutively. Inspect logs before retrying.', '模型连续两次未提供符合格式的回复。可查看记录后重试。'));
              break;
            }
            session.add(roleSystem(), t('Format Retry', '格式重试'), `${err.message}${t(' Retrying once automatically.', ' 将自动重试一次。')}`);
            log(style.yellow(`  ↻ ${t('Format error — retrying once:', '格式异常，自动重试一次：')} ${err.message}`));
            store.saveSession(session);
            continue;
          }
          throw err;
        }

        // Print concise stage outcome
        const lastMsg = session.messages[session.messages.length - 1];
        if (lastMsg && step !== Stage.Plan) {
          const preview = clip(lastMsg.body, 360).split('\n').map((l) => `    ${l}`).join('\n');
          log(style.dim(preview));
        }

        if (
          session.snapshots &&
          step === Stage.Review &&
          revision === session.revision &&
          (session.current > milestone || (
            session.next !== Stage.Work &&
            session.next !== Stage.Plan &&
            session.next !== Stage.Verify &&
            session.cards.filter((c) => c.group === milestone).every((c) => c.passed) &&
            reply.startsWith('PASS')
          ))
        ) {
          try {
            const hash = gitCheckpoint(session.directory, session.id, null, store.restoredDir);
            session.baseline = hash;
            session.points.push(`M${milestone} · ${new Date().toISOString().slice(5, 16).replace('T', ' ')} · ${hash}`);
            session.add(roleSystem(), t('Git Checkpoint', 'Git 检查点'), `M${milestone} · ${hash.slice(0, 12)}`);
            log(style.dim(`  ⚑ ${t('Git checkpoint saved:', '已保存 Git 检查点：')} M${milestone} (${hash.slice(0, 12)})`));
          } catch (err) {
            session.add(roleSystem(), t('Checkpoint Failed', '检查点失败'), redact(err.message));
            session.snapshots = false;
          }
        }

        formatRetries = 0;
        store.saveSession(session);
      }
    } catch (err) {
      if (err?.name === 'AbortError') {
        session.interrupt(t('Paused by user.', '已暂停。'));
      } else {
        const msg = redact(err?.message || String(err));
        const pauseNote = isQuotaError(msg)
          ? t('Quota, balance, or rate limit reached; paused safely. Resume once quota recovers.', '模型额度或速率已达上限，已安全暂停。等待额度恢复后可续跑。')
          : err?.name === 'TimeoutError'
            ? msg
            : t('Encountered an issue; inspect logs before resuming.', '本轮遇到问题，等待检查后继续。');
        session.interrupt(pauseNote);
        session.add(roleSystem(), t('Runtime Error', '运行错误'), msg);
        log(style.red(`\n× ${pauseNote}\n  ${msg}`));
      }
    } finally {
      process.off('SIGINT', onSigInt);
      session.elapsedSeconds += Math.round((Date.now() - startedAt) / 1000);
      session.active = false;
      store.saveSession(session);
    }

    if (session.next === Stage.Approval) {
      // Loop back to handle approval gate right away (clock was stopped!)
      continue;
    }
    break;
  }

  log('');
  log(rule());
  if (session.next === Stage.Done) {
    log(style.brightGreen(style.bold(`✓ ${session.reason || t('Completed', '已完成')}`)));
  } else {
    log(style.yellow(`⏸ ${session.reason || t('Paused', '已暂停')}`));
    log(style.dim(`  ${t('Resume with:', '续跑命令：')} cyanhem resume ${session.id.slice(0, 8)}`));
  }
  log(style.dim(`  ${t('Session', '会话')} ${session.id.slice(0, 8)} · ${session.progress()} · ${t('Calls', '调用')} ${session.calls} · ${t('Reworks', '返工')} ${session.reworks} · ${formatDuration(session.elapsedSeconds)}`));
  log(rule());
  return session;
}
