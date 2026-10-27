// 日志格式与 PC 端一致：[NET] → t s / [NET] ← t s，后面附上截断的 d 方便排查

const MAX_DETAIL = 160;

export function truncate(text: string, max = MAX_DETAIL): string {
  return text.length > max ? text.slice(0, max) + '…' : text;
}

function detail(d: unknown): string {
  return d === undefined ? '' : ' ' + truncate(JSON.stringify(d));
}

export function logSent(msg: { t: string; s: number; d?: unknown }): void {
  console.log(`[NET] → ${msg.t} ${msg.s}${detail(msg.d)}`);
}

export function logRecv(msg: { t: string; s?: unknown; d?: unknown }): void {
  console.log(`[NET] ← ${msg.t} ${String(msg.s)}${detail(msg.d)}`);
}

/** 协议层面的异常（未知类型、未知字段、格式不对）：忽略并打一条警告 */
export function warnNet(text: string): void {
  console.warn(`[NET] ⚠ ${text}`);
}

const warned = new Set<string>();

/** 同一个 key 只警告一次，免得高频消息刷屏 */
export function warnOnce(key: string, text: string): void {
  if (warned.has(key)) return;
  warned.add(key);
  warnNet(text);
}

export function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}
