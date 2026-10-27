// 震动预设：名字写死在协议里，具体波形在这里调手感。
//
// wave：若干段 [持续毫秒, 强度 0–1]，强度 0 即停顿（和协议里 vibrate.wave 的写法一样）
// repeat：-1 播一次；≥ 0 表示播完后从第几段开始循环，直到 stop 或更高优先级的震动
//
// 原型阶段用 RN 的 Vibration，只能开关：强度 > 0 一律当作开，所以 impact 的「衰减」现在体现不出来。
// 换成 Kotlin 原生模块（VibrationEffect.createWaveform）后强度才会生效，这里的数据不用改。

import type { VibratePreset, WaveSegment } from '../net/protocol';

export interface Waveform {
  wave: WaveSegment[];
  repeat: number;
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
