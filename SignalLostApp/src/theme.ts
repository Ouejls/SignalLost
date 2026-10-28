// 浅色实验室风格（参照莱茵生命）：浅灰底、白色面板、细线框、深色文字；
// 青绿表示正常，琥珀警告，红色严重；读数和代号用等宽字体

export const colors = {
  bg: '#e8ebea',
  bgIncoming: '#dde3e2',
  panel: '#f8f9f8',
  border: '#c4cccb',
  text: '#1b2225',
  dim: '#6b7578',
  faint: '#d3dad9',
  placeholder: '#9aa4a6',
  accent: '#0b8a7f',
  /** 主色的浅底，用于按钮、触摸板这类可操作区域 */
  accentSoft: 'rgba(11, 138, 127, 0.08)',
  accentPressed: 'rgba(11, 138, 127, 0.2)',
  amber: '#d4870a',
  red: '#d33a3a',
  /** 叠在界面上的面板（调试面板）底色 */
  overlay: 'rgba(240, 242, 241, 0.97)',
  flash: '#ffffff',
} as const;

export type Level = 'ok' | 'warn' | 'crit';

export const levelColor: Record<Level, string> = {
  ok: colors.accent,
  warn: colors.amber,
  crit: colors.red,
};

export const mono = 'monospace';
