// 深色科幻终端：颜色克制，青色正常、琥珀色警告、红色严重；读数用等宽字体

export const colors = {
  bg: '#05080a',
  bgIncoming: '#030d0e',
  panel: '#0a1215',
  border: '#172a2f',
  text: '#c4d4d6',
  dim: '#5e7478',
  faint: '#26363a',
  cyan: '#3fd0d4',
  amber: '#f2a83a',
  red: '#ff4f4f',
  flash: '#eaffff',
} as const;

export type Level = 'ok' | 'warn' | 'crit';

export const levelColor: Record<Level, string> = {
  ok: colors.cyan,
  warn: colors.amber,
  crit: colors.red,
};

export const mono = 'monospace';
