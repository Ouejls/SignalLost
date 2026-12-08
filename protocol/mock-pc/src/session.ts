import type { RawData, WebSocket } from 'ws';

import { logRecv, logSent, truncate, warn } from './netlog';
import {
  PHONE_MESSAGE_TYPES,
  type DataOf,
  type HelloData,
  type MotionData,
  type PcMessage,
  type PcMessageType,
  type PhoneMessage,
  type PhoneMessageType,
  type TouchData,
} from './protocol';

/** 任一方 6 秒没收到任何消息即判定断线 */
const TIMEOUT_MS = 6000;

/** 用来发现未知字段（只警告，不影响处理） */
const KNOWN_FIELDS: Record<PhoneMessageType, readonly string[]> = {
  hello: ['proto', 'code', 'device', 'screen', 'lang'],
  motion: ['g', 'r'],
  touch: ['id', 'p', 'x', 'y'],
  input: ['w', 'v'],
  lifecycle: ['state'],
  ping: ['t'],
};

export interface SessionEvents {
  hello(session: Session, d: Partial<HelloData>): void;
  /** 握手成功后收到的消息（ping 已在会话内回 pong，不会转发） */
  message(session: Session, msg: PhoneMessage): void;
  closed(session: Session): void;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function isVec3(value: unknown): boolean {
  return Array.isArray(value) && value.length === 3 && value.every((n) => typeof n === 'number' && Number.isFinite(n));
}

function isTouch(d: Record<string, unknown>): boolean {
  return (
    typeof d.id === 'number' &&
    (d.p === 0 || d.p === 1 || d.p === 2) &&
    typeof d.x === 'number' &&
    typeof d.y === 'number'
  );
}

function fmtVec(v: readonly unknown[] | undefined): string {
  return v ? `[${v.map((n) => (typeof n === 'number' ? n.toFixed(2) : String(n))).join(',')}]` : '[]';
}

/** 一条 WebSocket 连接，从握手到关闭 */
export class Session {
  /** 握手成功后为 true */
  ready = false;
  private seq = 0;
  private closed = false;
  private lastHeard = Date.now();
  private readonly warned = new Set<string>();
  private readonly timer: NodeJS.Timeout;
  private motion = { count: 0, lastS: 0, last: undefined as MotionData | undefined, since: Date.now() };
  private touchMoves = { count: 0, lastS: 0, last: undefined as TouchData | undefined };
  /** 不逐条打日志的发送（高频回传）：摘要名 → 这一秒的条数和最后一条 */
  private quietSends = new Map<string, { count: number; s: number; d: unknown }>();

  constructor(
    readonly id: number,
    private readonly ws: WebSocket,
    private readonly events: SessionEvents,
  ) {
    ws.on('message', (data, isBinary) => this.receive(data, isBinary));
    ws.on('close', () => this.handleClose());
    ws.on('error', (err) => warn(`#${id} 连接出错：${err.message}`));
    this.timer = setInterval(() => this.tick(), 250);
  }

  /** summary 不为空时不逐条打日志，每秒合并成一条摘要（用于测试区的高频回传） */
  send<T extends PcMessageType>(t: T, d: DataOf<PcMessage, T>, summary?: string): void {
    if (this.closed || this.ws.readyState !== this.ws.OPEN) return;
    const msg = { t, s: ++this.seq, d };
    this.ws.send(JSON.stringify(msg));
    if (summary === undefined) {
      logSent(msg);
      return;
    }
    const entry = this.quietSends.get(summary);
    if (entry) {
      entry.count += 1;
      entry.s = msg.s;
      entry.d = d;
    } else {
      this.quietSends.set(summary, { count: 1, s: msg.s, d });
    }
  }

  /** 正常关闭（已排队的消息会先发完） */
  close(code: number, reason: string): void {
    if (!this.closed) this.ws.close(code, reason);
  }

  private tick(): void {
    const now = Date.now();
    if (now - this.motion.since >= 1000) this.flushMotion(now);
    if (now - this.lastHeard > TIMEOUT_MS) {
      warn(`#${this.id} 6 秒没有收到任何消息，判定断线`);
      this.ws.terminate();
    }
  }

  /** motion、touch 的移动和高频回传每秒只打印一条摘要 */
  private flushMotion(now: number): void {
    for (const [summary, { count, s, d }] of this.quietSends) {
      console.log(`[NET] → ${summary} ${s} ×${count}/s 最近 ${truncate(JSON.stringify(d))}`);
    }
    this.quietSends.clear();
    const { count, lastS, last } = this.motion;
    if (count > 0) {
      console.log(`[NET] ← motion ${lastS} ×${count}/s g=${fmtVec(last?.g)} r=${fmtVec(last?.r)}`);
    }
    this.motion = { count: 0, lastS, last, since: now };
    const moves = this.touchMoves;
    if (moves.count > 0 && moves.last) {
      const { id, x, y } = moves.last;
      console.log(`[NET] ← touch 移动 ${moves.lastS} ×${moves.count}/s 最近 #${id} ${x.toFixed(3)},${y.toFixed(3)}`);
    }
    this.touchMoves = { count: 0, lastS: moves.lastS, last: moves.last };
  }

  private receive(data: RawData, isBinary: boolean): void {
    this.lastHeard = Date.now();
    if (isBinary) {
      warn('收到二进制帧，已忽略');
      return;
    }
    const text = data.toString();
    let parsed: unknown;
    try {
      parsed = JSON.parse(text);
    } catch {
      warn(`无法解析的 JSON，已忽略：${truncate(text)}`);
      return;
    }
    if (!isRecord(parsed) || typeof parsed.t !== 'string') {
      warn(`缺少 t 字段，已忽略：${truncate(text)}`);
      return;
    }

    const { t, s, d } = parsed;
    const isTouchMove = t === 'touch' && isRecord(d) && d.p === 1;
    if (t !== 'motion' && !isTouchMove) logRecv({ t, s, d });
    if (!(PHONE_MESSAGE_TYPES as readonly string[]).includes(t)) {
      warn(`未知消息类型 "${t}"，已忽略`);
      return;
    }
    const type = t as PhoneMessageType;
    if (d !== undefined && !isRecord(d)) {
      warn(`${t} 的 d 不是对象，已忽略`);
      return;
    }
    const body = d ?? {};
    this.warnUnknownFields(type, [
      ...Object.keys(parsed).filter((k) => k !== 't' && k !== 's' && k !== 'd'),
      ...Object.keys(body).filter((k) => !KNOWN_FIELDS[type].includes(k)).map((k) => `d.${k}`),
    ]);

    // 只把格式正确的记进摘要；格式不对的在下面警告并忽略
    if (type === 'motion' && isVec3(body.g) && isVec3(body.r)) {
      this.motion.count += 1;
      this.motion.lastS = typeof s === 'number' ? s : this.motion.lastS;
      this.motion.last = body as unknown as MotionData;
    } else if (isTouchMove && isTouch(body)) {
      this.touchMoves.count += 1;
      this.touchMoves.lastS = typeof s === 'number' ? s : this.touchMoves.lastS;
      this.touchMoves.last = body as unknown as TouchData;
    }

    if (type === 'hello') {
      if (this.ready) warn('重复的 hello，已忽略');
      else this.events.hello(this, body as Partial<HelloData>);
      return;
    }
    if (!this.ready) {
      // 握手前的 motion 直接丢掉，不逐条警告
      if (type !== 'motion') warn(`握手完成前收到 ${t}，已忽略`);
      return;
    }
    if (type === 'ping') {
      if (typeof body.t === 'number') this.send('pong', { t: body.t });
      else warn('ping 缺少数字类型的 d.t，无法回 pong');
      return;
    }
    if (type === 'input' && (typeof body.w !== 'string' || !['number', 'boolean'].includes(typeof body.v))) {
      warn('input 需要 w（字符串）和 v（数字或布尔），已忽略');
      return;
    }
    if (type === 'lifecycle' && body.state !== 'active' && body.state !== 'background') {
      warn(`lifecycle 的 state 只能是 active 或 background，收到 ${String(body.state)}，已忽略`);
      return;
    }
    if (type === 'motion' && !(isVec3(body.g) && isVec3(body.r))) {
      this.warnOnce('motion.shape', 'motion 的 g 和 r 需要各是 3 个数字的数组，已忽略');
      return;
    }
    if (type === 'touch' && !isTouch(body)) {
      warn('touch 需要 id（数字）、p（0 / 1 / 2）、x、y（数字），已忽略');
      return;
    }
    this.events.message(this, { t: type, s, d: body } as unknown as PhoneMessage);
  }

  /** 同一件事每条连接只警告一次 */
  private warnOnce(key: string, text: string): void {
    if (this.warned.has(key)) return;
    this.warned.add(key);
    warn(text);
  }

  /** 未知字段忽略并警告；同一字段每条连接只警告一次，免得 30Hz 的 motion 刷屏 */
  private warnUnknownFields(type: PhoneMessageType, fields: string[]): void {
    const fresh = fields.filter((f) => !this.warned.has(`${type}.${f}`));
    if (fresh.length === 0) return;
    for (const f of fresh) this.warned.add(`${type}.${f}`);
    warn(`${type} 带有未知字段 ${fresh.join(', ')}，已忽略这些字段`);
  }

  private handleClose(): void {
    if (this.closed) return;
    this.closed = true;
    clearInterval(this.timer);
    this.flushMotion(Date.now());
    this.events.closed(this);
  }
}
