// 测试台（默认剧本）：连上后直接下发一屏元件测试界面，不走开场接入（那个用 --opening）。
// 震动：手机拖滑杆、拨开关、按预设按钮发 input，这里回 vibrate；
// 陀螺仪、触摸：手机发 motion / touch，这里换算后和震动的回传一起按 10Hz 用 set 回传。

import { info } from './netlog';
import {
  PROTO_VERSION,
  type InputValue,
  type LifecycleState,
  type MotionData,
  type PhoneMessage,
  type ScreenData,
  type SetData,
  type TouchData,
  type VibratePreset,
  type WelcomeData,
  type Widget,
} from './protocol';
import type { Session } from './session';

const MOTION_HZ = 30;
const TOUCH_HZ = 30;
/** 回传间隔：协议要求 set 合并后最多 15Hz */
const ECHO_INTERVAL_MS = 100;
const TOUCH_PHASE = ['按下', '移动', '抬起'];
const PRESETS: readonly VibratePreset[] = ['tick', 'confirm', 'warn', 'alarm', 'impact'];
/** 预设按钮的 id：前缀 + 预设名 */
const PRESET_ID = 'vib-';

/** 弧度 → 角度，保留 1 位小数 */
function deg(rad: number): number {
  return Math.round(((rad * 180) / Math.PI) * 10) / 10;
}

function signed(n: number): string {
  return `${n >= 0 ? '+' : ''}${n.toFixed(1)}`;
}

export class TestBench {
  private session: Session | null = null;
  private background = false;

  // 震动：滑杆是协议强度 0–1，手机按自己的曲线换成马达值
  private level = 0.5;
  private holding = false;
  private vibText = '等待操作';
  // 陀螺仪、触摸：最近一次收到的数据
  private motion: MotionData | null = null;
  private touch: TouchData | null = null;
  /** 有变化、等下一次回传的值 */
  private pending: SetData = {};

  constructor() {
    setInterval(() => this.flush(), ECHO_INTERVAL_MS);
  }

  welcome(): WelcomeData {
    return { proto: PROTO_VERSION, motionHz: MOTION_HZ, touchHz: TOUCH_HZ };
  }

  /** 握手成功（welcome 已发出）：下发测试界面 */
  attach(session: Session): void {
    this.session = session;
    this.background = false;
    this.pending = {};
    info('测试台：下发元件测试界面');
    session.send('screen', this.screen());
    // 断线时手机会停掉震动，重连后把持续震动补发回去
    if (this.holding) this.sendHold();
  }

  detach(session: Session): void {
    if (this.session !== session) return;
    this.session = null;
    info('终端断线，等待重连…');
  }

  handle(msg: PhoneMessage): void {
    if (msg.t === 'input') this.onInput(msg.d.w, msg.d.v);
    else if (msg.t === 'lifecycle') this.onLifecycle(msg.d.state);
    else if (msg.t === 'motion') {
      this.motion = msg.d;
      Object.assign(this.pending, this.motionEcho());
    } else if (msg.t === 'touch') {
      this.touch = msg.d;
      Object.assign(this.pending, this.touchEcho());
    }
  }

  private onInput(w: string, v: InputValue): void {
    if (w === 'vibLevel' && typeof v === 'number') {
      this.level = Math.min(1, Math.max(0, v));
      if (this.holding) this.sendHold();
      else this.echoVib(`强度 ${this.level.toFixed(2)} · 持续震动没开`);
    } else if (w === 'vibHold' && typeof v === 'boolean') {
      this.holding = v;
      if (v) this.sendHold();
      else this.stop('关掉开关');
    } else if (w === 'vibStop' && v === 1) {
      this.stop('停止按钮');
    } else if (w.startsWith(PRESET_ID) && v === 1) {
      const preset = w.slice(PRESET_ID.length) as VibratePreset;
      if (!PRESETS.includes(preset)) return;
      // 预设会打断持续震动，开关跟着关掉
      this.setHolding(false);
      this.session?.send('vibrate', { preset, prio: 2 });
      this.echoVib(`预设 ${preset} · prio 2`);
    }
  }

  /** 持续震动：1 秒一段从头循环；滑杆一动就用新强度重发 */
  private sendHold(): void {
    this.session?.send('vibrate', { wave: [[1000, this.level]], repeat: 0, prio: 1 });
    this.echoVib(`持续 ${this.level.toFixed(2)} · prio 1 循环`);
  }

  private stop(reason: string): void {
    this.setHolding(false);
    this.session?.send('vibrate', { stop: true });
    this.echoVib(`停止 · ${reason}`);
  }

  private setHolding(on: boolean): void {
    if (this.holding === on) return;
    this.holding = on;
    this.pending.vibHold = on;
  }

  private echoVib(text: string): void {
    this.vibText = text;
    this.pending.vibEcho = text;
  }

  private onLifecycle(state: LifecycleState): void {
    this.background = state === 'background';
    info(this.background ? '终端切到后台' : '终端回到前台');
  }

  /** 按 10Hz 把有变化的值合并成一条 set 回传 */
  private flush(): void {
    if (!this.session || this.background || Object.keys(this.pending).length === 0) return;
    this.session.send('set', this.pending, 'set 回传');
    this.pending = {};
  }

  /** r = [α, β, γ] 换成角度；|g| 用来看晃动 */
  private motionEcho(): SetData {
    if (!this.motion) return {};
    const [alpha, beta, gamma] = this.motion.r;
    return {
      pitch: deg(beta),
      roll: deg(gamma),
      heading: `${signed(deg(alpha))}°`,
      gravity: Math.hypot(...this.motion.g).toFixed(2),
    };
  }

  private touchEcho(): SetData {
    if (!this.touch) return {};
    const { id, p, x, y } = this.touch;
    return { touchEcho: `${TOUCH_PHASE[p]} #${id}  ${x.toFixed(2)}, ${y.toFixed(2)}` };
  }

  private screen(): ScreenData {
    const motion = this.motionEcho();
    const presetButtons: Widget[] = PRESETS.map((p) => ({ id: `${PRESET_ID}${p}`, type: 'button', label: p }));
    return {
      id: 'bench',
      theme: 'normal',
      touch: false,
      widgets: [
        // 震动
        { id: 'vibLevel', type: 'slider', span: 2, label: '震动强度 · 协议值 0–1', steps: 0, value: this.level },
        { id: 'vibHold', type: 'switch', label: '持续震动', value: this.holding },
        { id: 'vibStop', type: 'button', label: '停止震动' },
        ...presetButtons,
        // 五个预设按钮排完一行还剩一个，回传占 3 列把这一行补满
        { id: 'vibEcho', type: 'text', span: 3, label: '震动 · 回传', mono: true, value: this.vibText },
        // 陀螺仪：手机发 motion，这里换算后回传
        { id: 'pitch', type: 'gauge', label: '俯仰 β · 回传', unit: '°', min: -90, max: 90, value: Number(motion.pitch ?? 0) },
        { id: 'roll', type: 'gauge', label: '横滚 γ · 回传', unit: '°', min: -180, max: 180, value: Number(motion.roll ?? 0) },
        { id: 'heading', type: 'text', label: '方位 α · 回传', mono: true, value: String(motion.heading ?? '—') },
        { id: 'gravity', type: 'text', label: '|g| m/s² · 回传', mono: true, value: String(motion.gravity ?? '—') },
        // 触摸：在 pad 里触摸，手机发 touch，这里回传阶段和坐标
        { id: 'touchPad', type: 'pad', span: 2, label: '触摸板' },
        {
          id: 'touchEcho',
          type: 'text',
          span: 2,
          label: '触摸 · 回传',
          mono: true,
          value: String(this.touchEcho().touchEcho ?? '等待触摸'),
        },
      ],
    };
  }
}
