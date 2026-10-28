// 按强度播放震动的原生模块（Kotlin 代码在 android/）。
// 用 requireOptionalNativeModule：手机上装的还是没有这个模块的旧 dev build 时，App 不会一启动就崩。

import { requireOptionalNativeModule } from 'expo';

interface SignalLostVibratorModule {
  hasAmplitudeControl(): boolean;
  vibrate(timings: number[], amplitudes: number[], repeat: number): void;
  cancel(): void;
}

const native = requireOptionalNativeModule<SignalLostVibratorModule>('SignalLostVibrator');

export const MAX_AMPLITUDE = 255;

/** 当前安装的 App 里有没有编进这个原生模块 */
export const isNativeVibratorAvailable = native !== null;

/** 马达能不能调强度；不能的话强度只有开 / 关 */
export function hasAmplitudeControl(): boolean {
  return native?.hasAmplitudeControl() ?? false;
}

/**
 * 播一段波形，替换正在播的震动。
 * timings：每段毫秒数；amplitudes：每段强度 0–255，0 为停；repeat：播完后从第几段开始循环，-1 只播一次
 */
export function vibrateWaveform(timings: number[], amplitudes: number[], repeat = -1): void {
  if (!native) throw new Error('SignalLostVibrator 原生模块不可用，需要重新构建 App');
  if (timings.length === 0 || timings.length !== amplitudes.length) {
    throw new Error('timings 和 amplitudes 的段数必须相同且不为空');
  }
  // 先取消正在播的：系统不让一次性的震动打断正在循环的（新的会被直接忽略），
  // 该不该打断由 src/vibration/vibrator.ts 的 prio 规则决定
  native.cancel();
  native.vibrate(
    timings.map((ms) => Math.max(0, Math.round(ms))),
    amplitudes.map((a) => Math.min(MAX_AMPLITUDE, Math.max(0, Math.round(a)))),
    repeat,
  );
}

export function cancelVibration(): void {
  native?.cancel();
}
