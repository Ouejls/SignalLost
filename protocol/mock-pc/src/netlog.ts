// 日志格式与手机端一致：[NET] → t s / [NET] ← t s，后面附上截断的 d 方便排查

const MAX_DETAIL = 160;

function detail(d: unknown): string {
  if (d === undefined) return '';
  const json = JSON.stringify(d);
  return ' ' + (json.length > MAX_DETAIL ? json.slice(0, MAX_DETAIL) + '…' : json);
}

export function logSent(msg: { t: string; s: number; d?: unknown }): void {
  console.log(`[NET] → ${msg.t} ${msg.s}${detail(msg.d)}`);
}

export function logRecv(msg: { t: string; s?: unknown; d?: unknown }): void {
  console.log(`[NET] ← ${msg.t} ${String(msg.s)}${detail(msg.d)}`);
}

export function warn(text: string): void {
  console.warn(`[NET] ⚠ ${text}`);
}

export function info(text: string): void {
  console.log(`[PC] ${text}`);
}

export function truncate(text: string): string {
  return text.length > MAX_DETAIL ? text.slice(0, MAX_DETAIL) + '…' : text;
}
