// WebSocket 连接管理：握手、心跳、断线判定、自动重连，以及记住上次成功连接的地址。
// 对外提供 send / subscribe，以及给界面用的连接状态和最近收发记录。

import { Dimensions, PixelRatio, Platform, type AppStateStatus } from 'react-native';

import { hasAmplitudeControl } from '../../modules/vibrator';
import { pairingLanguage } from '../ui/phone-language';
import { wsUrl, type Target } from './connect-url';
import { isRecord, logRecv, logSent, truncate, warnNet, warnOnce } from './net-log';
import {
  PC_MESSAGE_TYPES,
  PROTO_VERSION,
  type ConfigData,
  type DataOf,
  type ErrorData,
  type PcMessage,
  type PcMessageType,
  type PhoneMessage,
  type PhoneMessageType,
  type PongData,
  type WelcomeData,
} from './protocol';
import { clearTarget, loadTarget, saveTarget } from './saved-target';

/** 手机每 2 秒发 ping */
const PING_INTERVAL_MS = 2000;
/** 任一方 6 秒没收到任何消息即判定断线（也用作连接超时） */
const TIMEOUT_MS = 6000;
/** 断线后重连间隔 0.5 → 1 → 2 → 4 秒，之后每 5 秒一次 */
const BACKOFF_MS = [500, 1000, 2000, 4000];
const BACKOFF_STEADY_MS = 5000;
const HISTORY_SIZE = 20;

/** 用来发现未知字段（只警告，不影响处理）；set 的键是控件 id，不检查 */
const KNOWN_FIELDS: Partial<Record<PcMessageType, readonly string[]>> = {
  welcome: ['proto', 'motionHz', 'touchHz'],
  error: ['code', 'msg'],
  pong: ['t'],
  screen: ['id', 'theme', 'widgets', 'touch', 'lang'],
  vibrate: ['preset', 'wave', 'repeat', 'prio', 'stop'],
  haptic: ['base', 'zones'],
  fx: ['kind', 'ms'],
  config: ['motionHz', 'touchHz'],
};

/** 高频消息（motion、touch 的移动）不逐条打日志、不进调试记录，每秒打一条摘要 */
function isHighFrequency(t: PhoneMessageType, d: unknown): boolean {
  return t === 'motion' || (t === 'touch' && isRecord(d) && d.p === 1);
}

/**
 * idle：没有目标地址（显示连接界面）
 * connecting：正在连接一个还没成功过的地址（扫码或手动输入后）
 * online：握手成功
 * lost：成功过的地址断线了，正在自动重连（显示「信号丢失」）
 * failed：PC 回了 error（配对码错、版本不兼容、被顶替），不再自动重连
 */
export type LinkStatus = 'idle' | 'connecting' | 'online' | 'lost' | 'failed';

export interface LinkState {
  status: LinkStatus;
  target: Target | null;
  /** socket 已打开、hello 已发出，在等 welcome */
  handshaking: boolean;
  /** 自上次在线以来连续失败的次数 */
  attempt: number;
  /** 下次重连的时间戳（ms） */
  retryAt: number | null;
  /** 往返延迟（ms） */
  rttMs: number | null;
  /** 最近一次断线的原因 */
  reason: string | null;
  /** PC 回的 error */
  error: ErrorData | null;
  motionHz: number;
  touchHz: number;
}

export interface HistoryEntry {
  id: number;
  at: number;
  dir: '→' | '←';
  t: string;
  s: unknown;
  d: unknown;
}

type Listener = () => void;
type MessageListener = (msg: PcMessage) => void;

const INITIAL_STATE: LinkState = {
  status: 'idle',
  target: null,
  handshaking: false,
  attempt: 0,
  retryAt: null,
  rttMs: null,
  reason: null,
  error: null,
  motionHz: 30,
  touchHz: 30,
};

class Connection {
  private state = INITIAL_STATE;
  private history: HistoryEntry[] = [];
  private nextHistoryId = 1;
  private ws: WebSocket | null = null;
  /** 每建一次 socket 加 1，旧 socket 的回调一律忽略 */
  private generation = 0;
  private seq = 0;
  private lastHeard = 0;
  /** 当前地址握手成功过：断线后显示「信号丢失」并自动重连 */
  private established = false;
  private watchdog: ReturnType<typeof setInterval> | null = null;
  private pingTimer: ReturnType<typeof setInterval> | null = null;
  private retryTimer: ReturnType<typeof setTimeout> | null = null;
  /** 高频消息这一秒发了几条、最后一条是什么 */
  private readonly burst = new Map<string, { count: number; s: number; d: unknown }>();
  private burstTimer: ReturnType<typeof setInterval> | null = null;
  private readonly stateListeners = new Set<Listener>();
  private readonly historyListeners = new Set<Listener>();
  private readonly messageListeners = new Set<MessageListener>();

  getState = (): LinkState => this.state;
  getHistory = (): HistoryEntry[] => this.history;

  subscribeState = (listener: Listener): (() => void) => {
    this.stateListeners.add(listener);
    return () => this.stateListeners.delete(listener);
  };

  subscribeHistory = (listener: Listener): (() => void) => {
    this.historyListeners.add(listener);
    return () => this.historyListeners.delete(listener);
  };

  /** 订阅握手成功后 PC 发来的消息（含 welcome，不含 error / pong） */
  subscribe(listener: MessageListener): () => void {
    this.messageListeners.add(listener);
    return () => this.messageListeners.delete(listener);
  }

  /** App 启动时调用：有上次成功连接的地址就自动重连 */
  resume(): void {
    if (this.state.status !== 'idle') return;
    const saved = loadTarget();
    if (!saved) return;
    console.log(`[NET] 自动重连上次的地址 ${wsUrl(saved)}`);
    this.established = true;
    this.update({ status: 'lost', target: saved, attempt: 0, reason: null, error: null });
    this.open();
  }

  /** 扫码或手动输入后调用 */
  connect(target: Target): void {
    this.teardown();
    this.established = false;
    this.update({
      status: 'connecting',
      target,
      handshaking: false,
      attempt: 0,
      retryAt: null,
      rttMs: null,
      reason: null,
      error: null,
    });
    this.open();
  }

  /** 放弃当前连接，回到连接界面 */
  disconnect(): void {
    this.teardown();
    this.established = false;
    console.log('[NET] 已断开，回到连接界面');
    this.update({ status: 'idle', handshaking: false, attempt: 0, retryAt: null, rttMs: null });
  }

  send<T extends PhoneMessageType>(t: T, d: DataOf<PhoneMessage, T>): boolean {
    const ws = this.ws;
    if (!ws || ws.readyState !== WebSocket.OPEN) return false;
    // 握手完成前只发 hello
    if (t !== 'hello' && this.state.status !== 'online') return false;
    const msg = { t, s: ++this.seq, d };
    ws.send(JSON.stringify(msg));
    if (isHighFrequency(t, d)) {
      this.countBurst(t === 'touch' ? 'touch 移动' : t, msg.s, d);
    } else {
      logSent(msg);
      if (t !== 'ping') this.record('→', msg.t, msg.s, msg.d);
    }
    return true;
  }

  private countBurst(key: string, s: number, d: unknown): void {
    const entry = this.burst.get(key);
    if (entry) {
      entry.count += 1;
      entry.s = s;
      entry.d = d;
    } else {
      this.burst.set(key, { count: 1, s, d });
    }
    if (!this.burstTimer) this.burstTimer = setInterval(() => this.flushBurst(), 1000);
  }

  private flushBurst(): void {
    if (this.burst.size === 0) {
      if (this.burstTimer) clearInterval(this.burstTimer);
      this.burstTimer = null;
      return;
    }
    for (const [key, { count, s, d }] of this.burst) {
      console.log(`[NET] → ${key} ${s} ×${count}/s 最近 ${truncate(JSON.stringify(d))}`);
    }
    this.burst.clear();
  }

  /** 前后台切换：在线时发 lifecycle；回到前台时如果在等重连，立即重试 */
  handleAppState = (next: AppStateStatus): void => {
    if (next !== 'active' && next !== 'background') return;
    if (this.state.status === 'online') this.send('lifecycle', { state: next });
    if (next === 'active' && this.retryTimer) this.open();
  };

  private open(): void {
    const target = this.state.target;
    if (!target) return;
    this.teardown();
    const gen = this.generation;
    const url = wsUrl(target);
    console.log(`[NET] 连接 ${url}（第 ${this.state.attempt + 1} 次）`);
    this.seq = 0;
    this.lastHeard = Date.now();
    this.update({ handshaking: false, retryAt: null });

    const ws = new WebSocket(url);
    this.ws = ws;
    ws.onopen = () => {
      if (gen !== this.generation) return;
      this.lastHeard = Date.now();
      this.update({ handshaking: true });
      this.sendHello(target);
    };
    ws.onmessage = (event) => {
      if (gen === this.generation) this.receive(event.data);
    };
    ws.onerror = (event) => {
      if (gen !== this.generation) return;
      const message = (event as { message?: string }).message;
      console.log(`[NET] 连接出错：${message ?? '未知错误'}`);
    };
    ws.onclose = (event) => {
      if (gen !== this.generation) return;
      this.drop(`连接关闭（${event.code}${event.reason ? ' ' + event.reason : ''}）`);
    };
    this.watchdog = setInterval(() => {
      if (gen === this.generation && Date.now() - this.lastHeard > TIMEOUT_MS) {
        this.drop('6 秒没有收到任何消息');
      }
    }, 500);
  }

  /** 关掉当前 socket 和所有计时器（不改状态） */
  private teardown(): void {
    this.generation += 1;
    if (this.watchdog) clearInterval(this.watchdog);
    if (this.pingTimer) clearInterval(this.pingTimer);
    if (this.retryTimer) clearTimeout(this.retryTimer);
    this.watchdog = null;
    this.pingTimer = null;
    this.retryTimer = null;
    const ws = this.ws;
    this.ws = null;
    if (ws) {
      ws.onopen = null;
      ws.onmessage = null;
      ws.onerror = null;
      ws.onclose = null;
      try {
        ws.close();
      } catch {
        // 已经关闭
      }
    }
  }

  /** 断线：按退避间隔安排重连 */
  private drop(reason: string): void {
    this.teardown();
    const attempt = this.state.attempt;
    const delay = BACKOFF_MS[attempt] ?? BACKOFF_STEADY_MS;
    console.log(`[NET] 断线：${reason}，${delay}ms 后重连`);
    this.update({
      status: this.established ? 'lost' : 'connecting',
      handshaking: false,
      attempt: attempt + 1,
      retryAt: Date.now() + delay,
      rttMs: null,
      reason,
    });
    this.retryTimer = setTimeout(() => this.open(), delay);
  }

  private sendHello(target: Target): void {
    const { width, height } = Dimensions.get('screen');
    const scale = PixelRatio.get();
    const device =
      Platform.OS === 'android'
        ? { model: Platform.constants.Model, os: `android ${Platform.constants.Release}` }
        : { model: 'unknown', os: Platform.OS };
    this.send('hello', {
      proto: PROTO_VERSION,
      code: target.code,
      lang: pairingLanguage(),
      // 马达能不能调强度（震动走 modules/vibrator；不能调的手机暂不支持）
      device: { ...device, amplitude: hasAmplitudeControl() },
      screen: { w: Math.round(width * scale), h: Math.round(height * scale) },
    });
  }

  private receive(raw: unknown): void {
    this.lastHeard = Date.now();
    if (typeof raw !== 'string') {
      warnNet('收到非文本帧，已忽略');
      return;
    }
    let parsed: unknown;
    try {
      parsed = JSON.parse(raw);
    } catch {
      warnNet(`无法解析的 JSON，已忽略：${truncate(raw)}`);
      return;
    }
    if (!isRecord(parsed) || typeof parsed.t !== 'string') {
      warnNet(`缺少 t 字段，已忽略：${truncate(raw)}`);
      return;
    }

    const { t, s, d } = parsed;
    logRecv({ t, s, d });
    if (t !== 'pong') this.record('←', t, s, d);
    if (!(PC_MESSAGE_TYPES as readonly string[]).includes(t)) {
      warnNet(`未知消息类型 "${t}"，已忽略`);
      return;
    }
    const type = t as PcMessageType;
    if (d !== undefined && !isRecord(d)) {
      warnNet(`${t} 的 d 不是对象，已忽略`);
      return;
    }
    const body = d ?? {};
    const known = KNOWN_FIELDS[type];
    const unknown = [
      ...Object.keys(parsed).filter((k) => k !== 't' && k !== 's' && k !== 'd'),
      ...(known ? Object.keys(body).filter((k) => !known.includes(k)).map((k) => `d.${k}`) : []),
    ];
    for (const field of unknown) {
      warnOnce(`${t}.${field}`, `${t} 带有未知字段 ${field}，已忽略`);
    }

    const msg = { t: type, s, d: body } as unknown as PcMessage;
    switch (msg.t) {
      case 'welcome':
        if (this.onWelcome(msg.d)) this.emit(msg);
        return;
      case 'error':
        this.onError(msg.d);
        return;
      case 'pong':
        this.onPong(msg.d);
        return;
    }
    if (this.state.status !== 'online') {
      warnNet(`握手完成前收到 ${t}，已忽略`);
      return;
    }
    if (msg.t === 'config') this.onConfig(msg.d);
    this.emit(msg);
  }

  private onWelcome(d: WelcomeData): boolean {
    if (this.state.status === 'online') {
      warnNet('重复的 welcome，已忽略');
      return false;
    }
    if (d.proto !== PROTO_VERSION) warnNet(`PC 的协议版本是 ${String(d.proto)}，手机是 ${PROTO_VERSION}`);
    const target = this.state.target;
    if (target) saveTarget(target);
    this.established = true;
    this.update({
      status: 'online',
      handshaking: false,
      attempt: 0,
      retryAt: null,
      reason: null,
      error: null,
      motionHz: typeof d.motionHz === 'number' ? d.motionHz : 30,
      touchHz: typeof d.touchHz === 'number' ? d.touchHz : 30,
    });
    console.log('[NET] 握手成功');
    this.pingTimer = setInterval(() => this.send('ping', { t: Date.now() }), PING_INTERVAL_MS);
    return true;
  }

  private onError(d: ErrorData): void {
    warnNet(`PC 回 error：${String(d.code)} ${String(d.msg)}`);
    if (d.code !== 'badCode' && d.code !== 'badProto' && d.code !== 'replaced') return;
    this.teardown();
    // 配对码每次启动游戏都会换：配对码错或版本不对时，保存的地址已经没用了
    if (d.code !== 'replaced') clearTarget();
    this.established = false;
    this.update({ status: 'failed', handshaking: false, retryAt: null, rttMs: null, error: d });
  }

  private onPong(d: PongData): void {
    if (typeof d.t === 'number') this.update({ rttMs: Date.now() - d.t });
  }

  private onConfig(d: ConfigData): void {
    const patch: Partial<LinkState> = {};
    if (typeof d.motionHz === 'number') patch.motionHz = d.motionHz;
    if (typeof d.touchHz === 'number') patch.touchHz = d.touchHz;
    this.update(patch);
  }

  private emit(msg: PcMessage): void {
    for (const listener of this.messageListeners) {
      try {
        listener(msg);
      } catch (e) {
        console.error(`[NET] 处理 ${msg.t} 时出错`, e);
      }
    }
  }

  private record(dir: HistoryEntry['dir'], t: string, s: unknown, d: unknown): void {
    const entry = { id: this.nextHistoryId++, at: Date.now(), dir, t, s, d };
    this.history = [entry, ...this.history].slice(0, HISTORY_SIZE);
    for (const listener of this.historyListeners) listener();
  }

  private update(patch: Partial<LinkState>): void {
    this.state = { ...this.state, ...patch };
    for (const listener of this.stateListeners) listener();
  }
}

export const connection = new Connection();
