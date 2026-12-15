import readline from 'node:readline';

const useColor = Boolean(process.stdout.isTTY) && !process.env.NO_COLOR && process.env.TERM !== 'dumb';

const wrap = (code) => (text) => (useColor ? `\x1b[${code}m${text}\x1b[0m` : String(text));

export const style = {
  bold: wrap('1'),
  dim: wrap('2'),
  cyan: wrap('36'),
  brightCyan: wrap('96'),
  green: wrap('32'),
  brightGreen: wrap('92'),
  yellow: wrap('33'),
  blue: wrap('94'),
  magenta: wrap('95'),
  red: wrap('91'),
  gray: wrap('90'),
};

export function roleColor(role) {
  if (role === 'Antigravity') return style.brightGreen(role);
  if (role === 'Codex') return style.magenta(role);
  if (role === 'DeepSeek') return style.brightCyan(role);
  if (role === 'You' || role === '你') return style.bold(role);
  return style.yellow(role);
}

export function rule(char = '─', width = 68) {
  return style.gray(char.repeat(width));
}

export function header(title, subtitle = '') {
  console.log('');
  console.log(`${style.brightCyan(style.bold('◉ CYANHEM'))}  ${style.bold(title)}`);
  if (subtitle) console.log(`  ${style.dim(subtitle)}`);
  console.log(rule());
}

export function formatDuration(seconds) {
  const s = Math.max(0, Math.round(seconds));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const sec = s % 60;
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(h)}:${pad(m)}:${pad(sec)}`;
}

export function renderSessionSummary(session) {
  const doneCount = session.cards.filter((c) => c.passed).length;
  const total = session.cards.length;
  const ratio = total > 0 ? `${doneCount}/${total}` : '-';
  console.log(`${style.cyan('Session:')} ${session.id.slice(0, 12)}   ${style.cyan('Pair:')} ${session.displayActor(session.lead())} -> ${session.displayActor(session.partner())} (${session.dynamic ? 'dynamic' : 'fixed'})`);
  console.log(`${style.cyan('Phase:')}   ${session.phase()}   ${style.cyan('Round:')} ${session.round}/${session.lastRound()}   ${style.cyan('Criteria:')} ${ratio}   ${style.cyan('Calls:')} ${session.calls}${session.callBudget > 0 ? `/${session.callBudget}` : ''}   ${style.cyan('Reworks:')} ${session.reworks}`);
  if (session.cards.length > 0) {
    console.log('');
    console.log(session.tree());
  }
}

export function askLine(question) {
  return new Promise((resolve) => {
    const rl = readline.createInterface({ input: process.stdin, output: process.stdout });
    rl.question(question, (answer) => {
      rl.close();
      resolve(answer.trim());
    });
  });
}
