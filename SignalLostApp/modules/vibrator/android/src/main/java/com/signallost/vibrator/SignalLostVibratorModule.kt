package com.signallost.vibrator

import android.content.Context
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import expo.modules.kotlin.exception.Exceptions
import expo.modules.kotlin.modules.Module
import expo.modules.kotlin.modules.ModuleDefinition

// 按强度播放震动。RN 自带的 Vibration 只能开 / 关，这里用 VibrationEffect.createWaveform 控制每一段的强度。
class SignalLostVibratorModule : Module() {
  private val vibrator: Vibrator by lazy {
    val context = appContext.reactContext ?: throw Exceptions.ReactContextLost()
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
      (context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as VibratorManager).defaultVibrator
    } else {
      @Suppress("DEPRECATION")
      context.getSystemService(Context.VIBRATOR_SERVICE) as Vibrator
    }
  }

  override fun definition() = ModuleDefinition {
    Name("SignalLostVibrator")

    // false 表示马达只能开 / 关，强度会被忽略
    Function("hasAmplitudeControl") {
      Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && vibrator.hasAmplitudeControl()
    }

    // timings：每段毫秒数；amplitudes：每段强度 0–255，0 为停；repeat：播完后从第几段开始循环，-1 只播一次
    Function("vibrate") { timings: LongArray, amplitudes: IntArray, repeat: Int ->
      if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
        vibrator.vibrate(VibrationEffect.createWaveform(timings, amplitudes, repeat))
      } else {
        // Android 7 没有 VibrationEffect：强度大于 0 当作开，要循环就整段从头循环
        @Suppress("DEPRECATION")
        vibrator.vibrate(legacyPattern(timings, amplitudes), if (repeat >= 0) 0 else -1)
      }
    }

    Function("cancel") {
      vibrator.cancel()
    }
  }

  /** 旧接口的 pattern 是 [等待, 震, 停, 震, ...]，相邻同状态的段合并 */
  private fun legacyPattern(timings: LongArray, amplitudes: IntArray): LongArray {
    val pattern = mutableListOf(0L)
    var on = false
    for (i in timings.indices) {
      val segmentOn = amplitudes[i] > 0
      if (segmentOn == on) {
        pattern[pattern.lastIndex] += timings[i]
      } else {
        pattern.add(timings[i])
        on = segmentOn
      }
    }
    return pattern.toLongArray()
  }
}
