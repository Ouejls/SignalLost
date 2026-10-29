// 剧本：PROTOCOL.md「典型时序：开场接入」
// 握手成功即接入：flash → 维护界面 → 每秒更新氧气表盘并追加一行 log
//
// 游戏状态放在这里而不是连接里：终端断线重连后重发完整状态（screen + 全量 set）。

import { info } from './netlog';
import {
  PROTO_VERSION,
  type InputValue,
  type LedState,
  type LifecycleState,
  type PhoneMessage,
  type ScreenData,
  type SetData,
  type WelcomeData,
} from './protocol';
import type { Session } from './session';

const LOG_LINES = 6;
const MOTION_HZ = 30;
const TOUCH_HZ = 30;

function clock(seconds: number): string {
  const mm = String(Math.floor(seconds / 60)).padStart(2, '0');
  const ss = String(seconds % 60).padStart(2, '0');
  return `T+${mm}:${ss}`;
}

export class OpeningScript {
  private session: Session | null = null;
  private background = false;
  /** 开场接入之后为 true：再握手就是断线重连 */
  private started = false;

  // 维护界面的状态
  private elapsed = 0;
  private o2 = 85;
  private led: LedState = 'ok';
  private valveClosed = false;
  private log: string[] = ['SL-1 已接入'];

  constructor() {
    setInterval(() => this.tick(), 1000);
  }

  welcome(): WelcomeData {
    return { proto: PROTO_VERSION, motionHz: MOTION_HZ, touchHz: TOUCH_HZ };
  }

  /** 握手成功（welcome 已发出）：第一次是开场接入，之后是重连，发完整状态 */
  attach(session: Session): void {
    this.session = session;
    this.background = false;
    if (!this.started) {
      this.started = true;
      info('开场接入：终端已接入维修机器人，进入维护界面');
      session.send('fx', { kind: 'flash', ms: 300 });
      session.send('screen', this.maintScreen());
      session.send('set', { comms: this.appendLog('例行维护任务已下发') });
    } else {
      info('终端重连：重发维护界面和全量 set，游戏继续');
      session.send('screen', this.maintScreen());
      session.send('set', this.fullSet());
    }
  }

  detach(session: Session): void {
    if (this.session !== session) return;
    this.session = null;
    info('终端断线，游戏暂停，等待重连…');
  }

  handle(msg: PhoneMessage): void {
    if (msg.t === 'input') this.onInput(msg.d.w, msg.d.v);
    else if (msg.t === 'lifecycle') this.onLifecycle(msg.d.state);
  }

  private onInput(w: string, v: InputValue): void {
    if (w === 'valve2' && v === 1 && !this.valveClosed) this.closeValve();
  }

  private onLifecycle(state: LifecycleState): void {
    this.background = state === 'background';
    info(this.background ? '终端切到后台，游戏暂停' : '终端回到前台，游戏继续');
  }

  private closeValve(): void {
    this.valveClosed = true;
    this.session?.send('set', {
      valve2: { enabled: false, label: '2 号阀门已关闭' },
      comms: this.appendLog('2 号阀门已关闭'),
    });
    this.session?.send('vibrate', { preset: 'confirm', prio: 1 });
  }

  /** 每秒一次：氧气缓慢起伏（90 秒一个周期，会穿过 warn / crit），并追加一行 log */
  private tick(): void {
    if (!this.session || this.background) return;
    this.elapsed += 1;
    const wave = 50 + 35 * Math.cos((2 * Math.PI * this.elapsed) / 90);
    this.o2 = Math.round((wave + (Math.random() - 0.5) * 0.6) * 10) / 10;

    const set: SetData = { clock: clock(this.elapsed), o2: this.o2 };
    const led: LedState = this.o2 < 20 ? 'blink' : this.o2 < 40 ? 'warn' : 'ok';
    if (led !== this.led) {
      this.led = led;
      set.lifeLed = led;
    }
    set.comms = this.appendLog(`${clock(this.elapsed)} 氧气循环 ${this.o2.toFixed(1)}%`);
    this.session.send('set', set);
  }

  private appendLog(line: string): string {
    this.log = [...this.log, line].slice(-LOG_LINES);
    return line;
  }

  private maintScreen(): ScreenData {
    return {
      id: 'maint',
      theme: 'normal',
      touch: false,
      // 四列网格：时钟 + 氧气 + 生命维持一行，阀门 + 通讯一行
      widgets: [
        { id: 'clock', type: 'text', span: 2, label: '任务时间', mono: true, value: clock(this.elapsed) },
        { id: 'o2', type: 'gauge', label: '氧气循环', unit: '%', min: 0, max: 100, warn: 40, crit: 20, value: this.o2 },
        { id: 'lifeLed', type: 'led', label: '生命维持', value: this.led },
        {
          id: 'valve2',
          type: 'button',
          label: this.valveClosed ? '2 号阀门已关闭' : '关闭 2 号阀门',
          enabled: !this.valveClosed,
        },
        // 重连时把最近几行用换行拼起来作为初始值，log 历史不会丢
        { id: 'comms', type: 'log', span: 3, label: '通讯', lines: LOG_LINES, value: this.log.join('\n') },
      ],
    };
  }

  /** 全量 set：除 log 外所有控件的当前值（log 已在 screen 的初始值里） */
  private fullSet(): SetData {
    return {
      clock: clock(this.elapsed),
      o2: this.o2,
      lifeLed: this.led,
      valve2: {
        enabled: !this.valveClosed,
        label: this.valveClosed ? '2 号阀门已关闭' : '关闭 2 号阀门',
      },
    };
  }
}
