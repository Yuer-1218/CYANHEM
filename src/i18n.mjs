export const LANG_EN = 'en';
export const LANG_ZH = 'zh';

let currentLang = LANG_EN;

export function getLang() {
  return currentLang;
}

export function isZh(lang = currentLang) {
  return normalizeLang(lang) === LANG_ZH;
}

export function normalizeLang(value) {
  const v = String(value ?? '').trim().toLowerCase();
  if (v === 'zh' || v === 'zh-cn' || v === 'cn' || v === '中文' || v === '简体中文') return LANG_ZH;
  return LANG_EN;
}

export function setLang(value) {
  currentLang = normalizeLang(value);
  return currentLang;
}

export function t(en, zh, lang = currentLang) {
  return isZh(lang) ? zh : en;
}

export const LENS_KEYS = ['Functional', 'Architecture', 'Testing', 'UI', 'Regression'];

export function normalizeLens(raw) {
  const v = String(raw ?? '').trim().toLowerCase();
  if (v === 'functional' || v === 'func' || v === '功能') return 'Functional';
  if (v === 'architecture' || v === 'arch' || v === '架构') return 'Architecture';
  if (v === 'testing' || v === 'test' || v === '测试') return 'Testing';
  if (v === 'ui' || v === 'ux' || v === '界面') return 'UI';
  if (v === 'regression' || v === 'reg' || v === '回归') return 'Regression';
  return null;
}

export function lensLabel(key, lang = currentLang) {
  const norm = normalizeLens(key) ?? key;
  switch (norm) {
    case 'Functional': return t('Functional', '功能', lang);
    case 'Architecture': return t('Architecture', '架构', lang);
    case 'Testing': return t('Testing', '测试', lang);
    case 'UI': return t('UI', '界面', lang);
    case 'Regression': return t('Regression', '回归', lang);
    default: return String(key ?? '');
  }
}

export function roleYou(lang = currentLang) { return t('You', '你', lang); }
export function roleSystem(lang = currentLang) { return t('System', '系统', lang); }
export function roleLocal(lang = currentLang) { return t('Local', '本机', lang); }

export function isYouRole(role) { return role === 'You' || role === '你'; }
export function isNoteLabel(label) { return label === 'Note' || label === '补充'; }
export function isReworkLabel(label) { return label === 'Rework' || label === '需要返工'; }
export function isTestLabel(label) { return label === 'Test Result' || label === '测试结果'; }
export function isPassCheck(text) {
  return typeof text === 'string' && (text.startsWith('Passed · ') || text.startsWith('通过 · '));
}
export function isFailCheck(text) {
  return typeof text === 'string' && (text.startsWith('Failed') || text.startsWith('失败'));
}
