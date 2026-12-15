import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { normalizeLang, LANG_EN, t } from './i18n.mjs';
import { DEFAULT_DEEPSEEK_URL, DEFAULT_DEEPSEEK_MODEL, normalizeBaseUrl } from './deepseek.mjs';
import { Session, Stage, normalizeProvider, otherProvider } from './workflow.mjs';

export function resolveHome(customHome) {
  if (customHome) return path.resolve(customHome);
  if (process.env.CYANHEM_HOME) return path.resolve(process.env.CYANHEM_HOME);
  if (process.platform === 'win32') {
    const local = process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local');
    return path.join(local, 'CYANHEM-CLI');
  }
  const xdg = process.env.XDG_CONFIG_HOME || path.join(os.homedir(), '.config');
  return path.join(xdg, 'cyanhem');
}

export function defaultSettings() {
  return {
    lang: LANG_EN,
    guide: 'Codex',
    builder: 'Antigravity',
    dynamic: true,
    approvePlan: true,
    deep: true,
    memory: true,
    snapshots: false,
    limit: 12,
    timeout: 45,
    minutes: 480,
    callBudget: 0,
    approveTools: false,
    codexModel: '',
    agyModel: '',
    deepSeekModel: DEFAULT_DEEPSEEK_MODEL,
    deepSeekBaseUrl: DEFAULT_DEEPSEEK_URL,
    deepSeekApiKey: '',
  };
}

function clamp(n, min, max, fallback) {
  const num = Number.parseInt(String(n), 10);
  if (!Number.isFinite(num)) return fallback;
  return Math.max(min, Math.min(max, num));
}

function atomicWrite(filePath, content, { backup = false, secret = false } = {}) {
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  const tmp = `${filePath}.${process.pid}.${Date.now()}.tmp`;
  fs.writeFileSync(tmp, content, { encoding: 'utf8', mode: secret ? 0o600 : 0o644 });
  if (backup && fs.existsSync(filePath)) {
    try { fs.copyFileSync(filePath, `${filePath}.bak`); } catch { /* ignore */ }
  }
  fs.renameSync(tmp, filePath);
  if (secret && process.platform !== 'win32') {
    try { fs.chmodSync(filePath, 0o600); } catch { /* ignore */ }
  }
}

export class Store {
  constructor(customHome) {
    this.home = resolveHome(customHome);
    this.settingsPath = path.join(this.home, 'settings.json');
    this.sessionsDir = path.join(this.home, 'sessions');
    this.restoredDir = path.join(this.home, 'restored');
    fs.mkdirSync(this.sessionsDir, { recursive: true });
  }

  loadSettings() {
    const base = defaultSettings();
    try {
      if (!fs.existsSync(this.settingsPath)) return base;
      const stat = fs.statSync(this.settingsPath);
      if (stat.size > 32768) return base;
      const raw = JSON.parse(fs.readFileSync(this.settingsPath, 'utf8'));
      if (!raw || typeof raw !== 'object') return base;
      const guide = normalizeProvider(raw.guide) || 'Codex';
      const builder = normalizeProvider(raw.builder) || otherProvider(guide);
      let baseUrl = DEFAULT_DEEPSEEK_URL;
      try { baseUrl = normalizeBaseUrl(raw.deepSeekBaseUrl); } catch { baseUrl = DEFAULT_DEEPSEEK_URL; }
      return {
        lang: normalizeLang(raw.lang),
        guide,
        builder: builder === guide ? otherProvider(guide) : builder,
        dynamic: typeof raw.dynamic === 'boolean' ? raw.dynamic : base.dynamic,
        approvePlan: typeof raw.approvePlan === 'boolean' ? raw.approvePlan : base.approvePlan,
        deep: typeof raw.deep === 'boolean' ? raw.deep : base.deep,
        memory: typeof raw.memory === 'boolean' ? raw.memory : base.memory,
        snapshots: typeof raw.snapshots === 'boolean' ? raw.snapshots : base.snapshots,
        limit: clamp(raw.limit, 1, 24, base.limit),
        timeout: clamp(raw.timeout, 5, 240, base.timeout),
        minutes: clamp(raw.minutes, 1, 1440, base.minutes),
        callBudget: clamp(raw.callBudget, 0, 500, base.callBudget),
        approveTools: typeof raw.approveTools === 'boolean' ? raw.approveTools : false,
        codexModel: String(raw.codexModel ?? '').trim(),
        agyModel: String(raw.agyModel ?? '').trim(),
        deepSeekModel: String(raw.deepSeekModel ?? '').trim() || DEFAULT_DEEPSEEK_MODEL,
        deepSeekBaseUrl: baseUrl,
        deepSeekApiKey: String(raw.deepSeekApiKey ?? '').trim(),
      };
    } catch {
      return base;
    }
  }

  saveSettings(settings) {
    atomicWrite(this.settingsPath, JSON.stringify(settings, null, 2) + '\n', { secret: true });
  }

  resolveDeepSeekKey(settings) {
    const s = settings ?? this.loadSettings();
    return String(s.deepSeekApiKey || process.env.DEEPSEEK_API_KEY || '').trim();
  }

  saveSession(session) {
    session.updated = Date.now();
    const target = path.join(this.sessionsDir, `${session.id}.json`);
    atomicWrite(target, JSON.stringify(session.toJSON(), null, 2) + '\n', { backup: true });
  }

  loadSessionById(idOrPrefix) {
    const all = this.listSessions();
    if (!idOrPrefix) return all[0] ?? null;
    const needle = String(idOrPrefix).trim().toLowerCase();
    const exact = all.find((s) => s.id.toLowerCase() === needle);
    if (exact) return exact;
    const matches = all.filter((s) => s.id.toLowerCase().startsWith(needle));
    if (matches.length === 1) return matches[0];
    if (matches.length > 1) {
      throw new Error(t(`Ambiguous session ID prefix "${idOrPrefix}" (${matches.length} matches).`, `会话编号前缀 "${idOrPrefix}" 匹配到 ${matches.length} 条记录，请提供更多字符。`));
    }
    return null;
  }

  listSessions() {
    fs.mkdirSync(this.sessionsDir, { recursive: true });
    const files = fs.readdirSync(this.sessionsDir).filter((f) => f.endsWith('.json'));
    const sessions = [];
    this.errors = [];
    for (const file of files) {
      const full = path.join(this.sessionsDir, file);
      const expectedId = file.slice(0, -5);
      for (const candidate of [full, `${full}.bak`]) {
        if (!fs.existsSync(candidate)) continue;
        try {
          const stat = fs.statSync(candidate);
          if (stat.size > 16 * 1024 * 1024) throw new Error('Archive exceeds 16 MB');
          const data = JSON.parse(fs.readFileSync(candidate, 'utf8'));
          const session = Session.fromJSON(data, expectedId);
          if (session.active) {
            session.interrupt(t('Previous run did not exit cleanly; inspect before resuming.', '上次未正常结束，检查后可继续。'));
          }
          if (candidate !== full) {
            session.pause(t('Primary archive corrupted; restored from latest backup.', '主存档损坏，已从最近备份恢复。'));
          }
          sessions.push(session);
          break;
        } catch (err) {
          this.errors.push(`${path.basename(candidate)} · ${err.message}`);
        }
      }
    }
    sessions.sort((a, b) => (b.updated || 0) - (a.updated || 0));
    return sessions;
  }
}

export { Stage };
