// 播放 vibrate：preset / wave / repeat / stop 和 prio 规则。
// 原型阶段用 RN 的 Vibration（强度 > 0 一律当作开），之后换成 Kotlin 原生模块，协议不变。
// 每次开始、结束、停止、丢弃都打一条 [VIB] 日志，模拟器上感觉不到震动时靠它确认逻辑。

import { Vibration } from 'react-native';

import { connection } from '../net/connection';
import { isRecord, warnNet, warnOnce } from '../net/net-log';
import type { VibrateData, VibratePrio, WaveSegment } from '../net/protocol';
import { PRESETS, type Waveform } from './presets';

export interface Playing {
  label: string;
  prio: VibratePrio;
  loop: boolean;
  /** 一次性震动的结束时间；循环为 Infinity */
  endsAt: number;
}

let playing: Playing | null = null;
let timers: ReturnType<typeof setTimeout>[] = [];
const listeners = new Set<() => void>();

function log(text: string): void {
  console.log(`[VIB] ${text}`);
}

function setPlaying(next: Playing | null): void {
  playing = next;
  for (const listener of listeners) listener();
}

function clearTimers(): void {
  for (const timer of timers) clearTimeout(timer);
  timers = [];
}

/** 正在播的震动（一次性的播完后自动清空） */
export function getPlaying(): Playing | null {
  return playing;
}

export function subscribeVibration(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** wave → RN Vibration 的 pattern：[等待, 震, 停, 震, ...]，相邻同状态的段合并 */
export function toPattern(wave: WaveSegment[]): number[] {
  const pattern = [0];
  let on = false;
  for (const [ms, amp] of wave) {
    const duration = Math.max(0, Math.round(ms));
    const segmentOn = amp > 0;
    if (segmentOn === on) pattern[pattern.length - 1] += duration;
    else {
      pattern.push(duration);
      on = segmentOn;
    }
  }
  return pattern;
}

function totalMs(wave: WaveSegment[]): number {
  return wave.reduce((sum, [ms]) => sum + Math.max(0, ms), 0);
}

function isValidWave(wave: unknown): wave is WaveSegment[] {
  return (
    Array.isArray(wave) &&
    wave.length > 0 &&
    wave.every(
      (seg) =>
        Array.isArray(seg) &&
        seg.length === 2 &&
        typeof seg[0] === 'number' &&
        seg[0] >= 0 &&
        typeof seg[1] === 'number' &&
        seg[1] >= 0 &&
        seg[1] <= 1,
    )
  );
}

function start(label: string, { wave, repeat }: Waveform, prio: VibratePrio): void {
  if (playing) log(`打断 ${playing.label}`);
  clearTimers();
  Vibration.cancel();
  const total = totalMs(wave);
  if (repeat < 0) {
    Vibration.vibrate(toPattern(wave), false);
    setPlaying({ label, prio, loop: false, endsAt: Date.now() + total });
    log(`开始 ${label}（prio ${prio}，${total}ms）`);
    timers.push(
      setTimeout(() => {
        log(`结束 ${label}`);
        setPlaying(null);
      }, total),
    );
  } else if (repeat === 0) {
    Vibration.vibrate(toPattern(wave), true);
    setPlaying({ label, prio, loop: true, endsAt: Infinity });
    log(`开始 ${label}（prio ${prio}，循环）`);
  } else {
    // RN 只能从头循环：先完整播一遍，播完再从第 repeat 段开始循环
    Vibration.vibrate(toPattern(wave), false);
    timers.push(setTimeout(() => Vibration.vibrate(toPattern(wave.slice(repeat)), true), total));
    setPlaying({ label, prio, loop: true, endsAt: Infinity });
    log(`开始 ${label}（prio ${prio}，播完后从第 ${repeat} 段循环）`);
  }
}

export function stopVibration(reason: string): void {
  clearTimers();
  Vibration.cancel();
  if (playing) log(`停止 ${playing.label}（${reason}）`);
  else log(`停止（${reason}，当前没有震动）`);
  setPlaying(null);
}

/** 处理 PC 发来的 vibrate */
export function handleVibrate(d: VibrateData): void {
  if ('stop' in d && d.stop === true) {
    stopVibration('stop');
    return;
  }

  let label: string;
  let waveform: Waveform;
  if ('preset' in d && typeof d.preset === 'string') {
    const preset = PRESETS[d.preset];
    if (!preset) {
      warnNet(`未知的震动预设 "${d.preset}"，已忽略`);
      return;
    }
    label = d.preset;
    waveform = preset;
  } else if ('wave' in d) {
    if (!isValidWave(d.wave)) {
      warnNet('vibrate.wave 格式不对（需要 [毫秒, 强度 0–1] 的数组），已忽略');
      return;
    }
    let repeat = typeof d.repeat === 'number' ? Math.trunc(d.repeat) : -1;
    if (repeat >= d.wave.length) {
      warnNet(`vibrate.repeat=${repeat} 超出段数 ${d.wave.length}，按播一次处理`);
      repeat = -1;
    }
    label = 'wave';
    waveform = { wave: d.wave, repeat };
  } else {
    warnNet('vibrate 需要 preset、wave 或 stop 之一，已忽略');
    return;
  }

  const prio: VibratePrio = d.prio === 0 || d.prio === 2 ? d.prio : 1;
  // 新震动优先级 ≥ 正在播的才打断它，否则丢弃
  if (playing && prio < playing.prio) {
    log(`丢弃 ${label}（prio ${prio} < 正在播的 ${playing.label} prio ${playing.prio}）`);
    return;
  }
  start(label, waveform, prio);
}

/** 控件的本地反馈：只在没有别的震动时播，不打断 PC 下发的震动 */
export function playTick(): void {
  if (playing) {
    log(`跳过本地 tick（正在播 ${playing.label}）`);
    return;
  }
  start('tick', PRESETS.tick, 0);
}

/** 触感地图：这一阶段还没实现 */
function handleHaptic(d: unknown): void {
  const zones = isRecord(d) && Array.isArray(d.zones) ? d.zones.length : 0;
  warnOnce('haptic', `haptic 触感地图暂未实现，已忽略（${zones} 个区域）`);
}

/** 开始接收 vibrate / haptic；断线时停止震动（重连后 PC 会重发需要的震动）。返回取消订阅函数 */
export function startVibration(): () => void {
  const offMessages = connection.subscribe((msg) => {
    if (msg.t === 'vibrate') handleVibrate(msg.d);
    else if (msg.t === 'haptic') handleHaptic(msg.d);
  });
  const offState = connection.subscribeState(() => {
    if (playing && connection.getState().status !== 'online') stopVibration('连接断开');
  });
  return () => {
    offMessages();
    offState();
  };
}
