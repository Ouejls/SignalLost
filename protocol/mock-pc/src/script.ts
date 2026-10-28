// 剧本：PROTOCOL.md「典型时序：开场来电」
// 来电界面 + ring → 等玩家接听 → 停震 + flash → 维护界面 → 每秒更新氧气表盘并追加一行 log
//
// 游戏状态放在这里而不是连接里：终端断线重连后按当前阶段重发完整状态（screen + 全量 set）。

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

type Phase = 'incoming' | 'maint';

const LOG_LINES = 6;
const TOUCH_HZ = 30;

function clock(seconds: number): string {
  const mm = String(Math.floor(seconds / 60)).padStart(2, '0');
  const ss = String(seconds % 60).padStart(2, '0');
  return `T+${mm}:${ss}`;
}

const INCOMING_SCREEN: ScreenData = {
  id: 'incoming',
  theme: 'incoming',
  touch: false,
  widgets: [
    { id: 'caller', type: 'text', span: 4, value: '未知来电 · SL-1' },
    { id: 'answer', type: 'button', span: 4, label: '接听' },
  ],
};

export class OpeningScript {
  private phase: Phase = 'incoming';
  private session: Session | null = null;
  private background = false;
  private motionHz = 0;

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
    return { proto: PROTO_VERSION, motionHz: this.motionHz, touchHz: TOUCH_HZ };
  }

  /** 握手成功（welcome 已发出）：按当前阶段发完整状态 */
  attach(session: Session): void {
    this.session = session;
    this.background = false;
    if (this.phase === 'incoming') {
      info('开场来电：等待玩家接听');
      session.send('screen', INCOMING_SCREEN);
      session.send('vibrate', { preset: 'ring', prio: 1 });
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
    if (this.phase === 'incoming' && w === 'answer' && v === 1) this.answer();
    else if (this.phase === 'maint' && w === 'valve2' && v === 1 && !this.valveClosed) this.closeValve();
  }

  private onLifecycle(state: LifecycleState): void {
    this.background = state === 'background';
    info(this.background ? '终端切到后台，游戏暂停' : '终端回到前台，游戏继续');
  }

  private answer(): void {
    const session = this.session;
    if (!session) return;
    info('玩家接听：停止响铃，进入维护界面');
    this.phase = 'maint';
    session.send('vibrate', { stop: true });
    session.send('fx', { kind: 'flash', ms: 300 });
    session.send('screen', this.maintScreen());
    session.send('set', { comms: this.appendLog('例行维护任务已下发') });
    this.motionHz = 30;
    session.send('config', { motionHz: this.motionHz });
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
    if (!this.session || this.background || this.phase !== 'maint') return;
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
