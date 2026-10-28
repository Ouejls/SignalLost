// 震动手感都在这里调：预设波形（名字写死在协议里），以及协议强度 0–1 换成马达值 0–255 的曲线。
//
// wave：若干段 [持续毫秒, 强度 0–1]，强度 0 即停顿（和协议里 vibrate.wave 的写法一样）
// repeat：-1 播一次；≥ 0 表示播完后从第几段开始循环，直到 stop 或更高优先级的震动

import type { VibratePreset, WaveSegment } from '../net/protocol';

export interface Waveform {
  wave: WaveSegment[];
  repeat: number;
}

// 强度曲线：马达值 = min + (max − min) × a^gamma，a 为 0 时不震。
// vivo X200 Pro 实测（系统振动强度设置会再打约 7 折）：马达值 40 刚好能感觉到，120 算中等，255 不算太猛。
// 曲线从「刚好能感觉到」起步，并让 a = 0.5 正好是「中等」，这样 PC 写的任何非 0 强度都能感觉到。
export const AMPLITUDE_CURVE = { min: 40, max: 255, gamma: 1.43 };

/** 协议强度 0–1 → 马达值 0–255 */
export function toMotorAmplitude(a: number): number {
  if (a <= 0) return 0;
  const { min, max, gamma } = AMPLITUDE_CURVE;
  return Math.round(min + (max - min) * Math.min(1, a) ** gamma);
}

export const PRESETS: Record<VibratePreset, Waveform> = {
  // 开场来电：类似手机来电的长震动，循环
  ring: {
    wave: [
      [900, 1],
      [500, 0],
      [900, 1],
      [1400, 0],
    ],
    repeat: 0,
  },
  // 控件反馈、旋钮刻度：极短、清脆
  tick: { wave: [[15, 1]], repeat: -1 },
  // 操作成功、修复完成：两下轻快
  confirm: {
    wave: [
      [40, 0.7],
      [80, 0],
      [40, 0.7],
    ],
    repeat: -1,
  },
  // 数值异常：三下中等强度
  warn: {
    wave: [
      [120, 0.6],
      [110, 0],
      [120, 0.6],
      [110, 0],
      [120, 0.6],
    ],
    repeat: -1,
  },
  // 严重故障：强、急促，循环
  alarm: {
    wave: [
      [220, 1],
      [100, 0],
    ],
    repeat: 0,
  },
  // 站体撞击、爆炸：一下重击后衰减
  impact: {
    wave: [
      [80, 1],
      [70, 0.6],
      [90, 0.35],
      [120, 0.15],
    ],
    repeat: -1,
  },
};
