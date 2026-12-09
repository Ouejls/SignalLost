// Signal Lost 通信协议 v1：消息类型定义
//
// 唯一依据是 protocol/PROTOCOL.md。本文件有两份，内容必须完全一致：
//   protocol/mock-pc/src/protocol.ts
//   SignalLostApp/src/net/protocol.ts
// 改协议时先改 PROTOCOL.md，再同时改这两份。这里只放类型和常量，不依赖任何运行环境。

export const PROTO_VERSION = 1;
export const DEFAULT_PORT = 8765;
export const WS_PATH = '/terminal';
/** 二维码内容：signallost://connect?host=192.168.1.23&port=8765&code=K7QX */
export const CONNECT_URL_PREFIX = 'signallost://connect';

/** 每条消息只有三个顶层字段：类型、发送方自增序号（每条连接从 1 开始）、内容 */
export interface Msg<T extends string, D> {
  t: T;
  s: number;
  d: D;
}

/** 取某类消息的 d 类型，例如 DataOf<PcMessage, 'screen'> */
export type DataOf<M extends Msg<string, unknown>, T extends M['t']> = Extract<M, { t: T }>['d'];

export type Vec3 = [number, number, number];

// ---------------------------------------------------------------------------
// 手机 → PC
// ---------------------------------------------------------------------------

export interface HelloData {
  proto: number;
  code: string;
  lang?: 'en' | 'zh';
  device: {
    model: string;
    os: string;
    /** 马达是否支持调强度（Android Vibrator.hasAmplitudeControl()） */
    amplitude: boolean;
  };
  screen: { w: number; h: number };
}

/** g：含重力的加速度（m/s²）；r：姿态角（弧度）。原样转发 DeviceMotion 读数 */
export interface MotionData {
  g: Vec3;
  r: Vec3;
}

/** 0 按下、1 移动、2 抬起 */
export type TouchPhase = 0 | 1 | 2;

/** 坐标是相对触摸区（全屏或 pad 控件）的 0–1，左上角为原点 */
export interface TouchData {
  id: number;
  p: TouchPhase;
  x: number;
  y: number;
}

/** button：按下 1、松开 0；switch：true/false；slider、knob：0–1 */
export type InputValue = number | boolean;

export interface InputData {
  /** 控件 id */
  w: string;
  v: InputValue;
}

export type LifecycleState = 'active' | 'background';

export interface LifecycleData {
  state: LifecycleState;
}

/** t：手机本地时间（ms） */
export interface PingData {
  t: number;
}

export type PhoneMessage =
  | Msg<'hello', HelloData>
  | Msg<'motion', MotionData>
  | Msg<'touch', TouchData>
  | Msg<'input', InputData>
  | Msg<'lifecycle', LifecycleData>
  | Msg<'ping', PingData>;

export type PhoneMessageType = PhoneMessage['t'];

export const PHONE_MESSAGE_TYPES: readonly PhoneMessageType[] = [
  'hello',
  'motion',
  'touch',
  'input',
  'lifecycle',
  'ping',
];

// ---------------------------------------------------------------------------
// PC → 手机
// ---------------------------------------------------------------------------

export interface WelcomeData {
  proto: number;
  motionHz: number;
  touchHz: number;
}

/** replaced：被新连接顶替 */
export type ErrorCode = 'badCode' | 'badProto' | 'replaced';

export interface ErrorData {
  code: ErrorCode;
  msg: string;
}

/** 原样带回 ping 的 t */
export interface PongData {
  t: number;
}

export type Theme = 'normal' | 'alert' | 'dark';

/**
 * 整屏替换。touch 为 true 时屏幕变成全屏触摸区，不显示控件，开始发 touch。
 * 一屏最多一个触摸区：touch 和 pad 控件二选一
 */
export interface ScreenData {
  id: string;
  lang?: 'en' | 'zh';
  theme: Theme;
  widgets: Widget[];
  touch?: boolean;
}

export type WidgetType =
  | 'gauge'
  | 'bar'
  | 'wave'
  | 'led'
  | 'text'
  | 'log'
  | 'button'
  | 'switch'
  | 'slider'
  | 'knob'
  | 'pad';

export type LedState = 'off' | 'ok' | 'warn' | 'crit' | 'blink';

/** 通用字段：id 全屏唯一；span 占四列网格里的 1–4 列，默认 1；enabled 默认 true */
interface WidgetBase {
  id: string;
  label?: string;
  span?: 1 | 2 | 3 | 4;
  enabled?: boolean;
}

export interface GaugeWidget extends WidgetBase {
  type: 'gauge';
  min?: number;
  max?: number;
  unit?: string;
  warn?: number;
  crit?: number;
  value?: number;
}

export interface BarWidget extends WidgetBase {
  type: 'bar';
  min?: number;
  max?: number;
  unit?: string;
  warn?: number;
  crit?: number;
  value?: number;
}

/** 每次 set 追加一个点 */
export interface WaveWidget extends WidgetBase {
  type: 'wave';
  min?: number;
  max?: number;
  value?: number;
}

export interface LedWidget extends WidgetBase {
  type: 'led';
  value?: LedState;
}

export interface TextWidget extends WidgetBase {
  type: 'text';
  mono?: boolean;
  value?: string;
}

/** lines：保留行数，默认 6；每次 set 追加一行 */
export interface LogWidget extends WidgetBase {
  type: 'log';
  lines?: number;
  value?: string;
}

/** hold：需要长按的毫秒数 */
export interface ButtonWidget extends WidgetBase {
  type: 'button';
  hold?: number;
}

export interface SwitchWidget extends WidgetBase {
  type: 'switch';
  value?: boolean;
}

/** steps：0 为连续 */
export interface SliderWidget extends WidgetBase {
  type: 'slider';
  steps?: number;
  value?: number;
}

export interface KnobWidget extends WidgetBase {
  type: 'knob';
  steps?: number;
  value?: number;
}

/** 触摸板：在区域内按下才发 touch，坐标相对这块区域，移出后限制在 0–1；不发 input */
export interface PadWidget extends WidgetBase {
  type: 'pad';
}

export type Widget =
  | GaugeWidget
  | BarWidget
  | WaveWidget
  | LedWidget
  | TextWidget
  | LogWidget
  | ButtonWidget
  | SwitchWidget
  | SliderWidget
  | KnobWidget
  | PadWidget;

export type WidgetValue = number | string | boolean;

type WidgetFields<W> = W extends Widget ? Partial<Omit<W, 'id' | 'type'>> : never;

/** set 里的对象值：属性补丁，例如 { "enabled": false, "label": "阀门已卡死" } */
export type WidgetPatch = WidgetFields<Widget>;

/** 控件 id → 新值；普通值更新 value，对象当作属性补丁 */
export type SetData = Record<string, WidgetValue | WidgetPatch>;

export type VibratePreset = 'tick' | 'confirm' | 'warn' | 'alarm' | 'impact';

/** 0 环境、1 普通（默认）、2 告警 */
export type VibratePrio = 0 | 1 | 2;

/** [持续毫秒, 强度 0–1]，强度 0 即停顿 */
export type WaveSegment = [number, number];

export interface VibratePresetData {
  preset: VibratePreset;
  prio?: VibratePrio;
}

export interface VibrateWaveData {
  wave: WaveSegment[];
  /** -1 播一次；≥ 0 表示播完后从第几段开始循环 */
  repeat?: number;
  prio?: VibratePrio;
}

/** 不论优先级一律生效 */
export interface VibrateStopData {
  stop: true;
}

export type VibrateData = VibratePresetData | VibrateWaveData | VibrateStopData;

/** 半径 r 内为 amp，之后在 fall 距离内线性降到 0；距离按屏幕短边归一化 */
export interface HapticZone {
  id: string;
  x: number;
  y: number;
  r: number;
  fall: number;
  amp: number;
  /** 0 为持续震动；> 0 为按这个毫秒周期一开一关 */
  pulse: number;
}

/** zones 为空数组即关闭触感地图 */
export interface HapticData {
  base: number;
  zones: HapticZone[];
}

export type FxKind = 'glitch' | 'flash' | 'blackout' | 'shake';

/** ms 为 0 表示持续到下一条 fx */
export interface FxData {
  kind: FxKind;
  ms: number;
}

/** 只带要改的字段 */
export interface ConfigData {
  motionHz?: number;
  touchHz?: number;
}

export type PcMessage =
  | Msg<'welcome', WelcomeData>
  | Msg<'error', ErrorData>
  | Msg<'pong', PongData>
  | Msg<'screen', ScreenData>
  | Msg<'set', SetData>
  | Msg<'vibrate', VibrateData>
  | Msg<'haptic', HapticData>
  | Msg<'fx', FxData>
  | Msg<'config', ConfigData>;

export type PcMessageType = PcMessage['t'];

export const PC_MESSAGE_TYPES: readonly PcMessageType[] = [
  'welcome',
  'error',
  'pong',
  'screen',
  'set',
  'vibrate',
  'haptic',
  'fx',
  'config',
];
