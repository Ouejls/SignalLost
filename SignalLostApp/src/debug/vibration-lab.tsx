import { Host, Slider } from '@expo/ui';
import { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { AppState, Pressable, ScrollView, Text, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  cancelVibration,
  hasAmplitudeControl,
  isNativeVibratorAvailable,
  MAX_AMPLITUDE,
  vibrateWaveform,
} from '../../modules/vibrator';
import type { VibratePreset } from '../net/protocol';
import { colors, mono } from '../theme';
import { TextButton } from '../ui/text-button';
import { PRESETS } from '../vibration/presets';
import { getPlaying, handleVibrate, stopVibration, subscribeVibration } from '../vibration/vibrator';

// 拖动滑条时最多每隔这么久重新下发一次，免得每一帧都重启马达
const UPDATE_INTERVAL_MS = 60;
// 持续震动：一段 1 秒的波形从头循环
const LOOP_SEGMENT_MS = 1000;

const PRESET_NAMES = Object.keys(PRESETS) as VibratePreset[];

function log(text: string): void {
  console.log(`[VIB] 强度测试：${text}`);
}

/** 预设按钮上的小字：循环，或者总时长 */
function presetSummary(name: VibratePreset): string {
  const { wave, repeat } = PRESETS[name];
  return repeat >= 0 ? '循环' : `${wave.reduce((sum, [ms]) => sum + ms, 0)}ms`;
}

function SectionTitle({ children }: { children: string }) {
  return (
    <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
      <View style={{ width: 3, height: 11, backgroundColor: colors.accent }} />
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 12, letterSpacing: 1 }}>{children}</Text>
    </View>
  );
}

function InfoRow({ k, v, color }: { k: string; v: string; color: string }) {
  return (
    <View style={{ flexDirection: 'row', gap: 12 }}>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 13, width: 72 }}>{k}</Text>
      <Text selectable style={{ flex: 1, color, fontFamily: mono, fontSize: 13 }}>
        {v}
      </Text>
    </View>
  );
}

function PresetButton({ name, active, onPress }: { name: VibratePreset; active: boolean; onPress: () => void }) {
  return (
    <Pressable
      onPress={onPress}
      accessibilityRole="button"
      style={({ pressed }) => ({
        flexBasis: '30%',
        flexGrow: 1,
        minHeight: 52,
        alignItems: 'center',
        justifyContent: 'center',
        gap: 2,
        borderWidth: 1,
        borderRadius: 2,
        borderColor: active ? colors.accent : colors.border,
        backgroundColor: pressed ? colors.accentPressed : active ? colors.accentSoft : colors.panel,
      })}
    >
      <Text style={{ color: active ? colors.accent : colors.text, fontFamily: mono, fontSize: 15 }}>{name}</Text>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11 }}>{presetSummary(name)}</Text>
    </Pressable>
  );
}

/** 震动测试（调试用，不走协议）：持续震动直接设马达值找手感；预设按钮和 PC 下发的预设走同一套逻辑 */
export function VibrationLab({ onClose }: { onClose: () => void }) {
  const insets = useSafeAreaInsets();
  const [amplitude, setAmplitude] = useState(128);
  const [running, setRunning] = useState(false);
  const [amplitudeControl] = useState(hasAmplitudeControl);
  const playing = useSyncExternalStore(subscribeVibration, getPlaying);
  const lastApplied = useRef(0);
  // 持续震动是否还占着马达；点了预设就由预设接管，停掉持续震动时不能把预设也取消
  const ownsMotor = useRef(false);

  // 开始 / 停止；关闭面板、切到后台时也会走这里的清理停掉震动
  useEffect(() => {
    if (!running) return;
    ownsMotor.current = true;
    log('开始');
    const appState = AppState.addEventListener('change', (next) => {
      if (next !== 'active') setRunning(false);
    });
    return () => {
      appState.remove();
      if (ownsMotor.current) cancelVibration();
      ownsMotor.current = false;
      log('停止');
    };
  }, [running]);

  // 开着的时候强度一变就重新下发，拖动中限频
  useEffect(() => {
    if (!running) return;
    const apply = () => {
      if (!ownsMotor.current) return;
      lastApplied.current = Date.now();
      if (amplitude === 0) cancelVibration();
      else vibrateWaveform([LOOP_SEGMENT_MS], [amplitude], 0);
      log(`强度 ${amplitude}/${MAX_AMPLITUDE}`);
    };
    const wait = lastApplied.current + UPDATE_INTERVAL_MS - Date.now();
    if (wait <= 0) {
      apply();
      return;
    }
    const timer = setTimeout(apply, wait);
    return () => clearTimeout(timer);
  }, [running, amplitude]);

  const toggleRunning = () => {
    // 先停掉在播的预设或 PC 震动，免得调试面板里的「震动」状态和马达对不上
    if (!running && getPlaying()) stopVibration('开始持续震动');
    setRunning(!running);
  };

  const playPreset = (name: VibratePreset) => {
    ownsMotor.current = false;
    setRunning(false);
    handleVibrate({ preset: name, prio: 2 });
  };

  const percent = Math.round((amplitude / MAX_AMPLITUDE) * 100);

  return (
    <View style={{ position: 'absolute', top: 0, left: 0, right: 0, bottom: 0, backgroundColor: colors.bg }}>
      <ScrollView
        contentContainerStyle={{
          paddingTop: insets.top + 12,
          paddingBottom: insets.bottom + 16,
          paddingLeft: insets.left + 24,
          paddingRight: insets.right + 24,
          gap: 14,
        }}
      >
        <View style={{ flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between' }}>
          <Text style={{ color: colors.text, fontFamily: mono, fontSize: 18, letterSpacing: 2 }}>震动测试</Text>
          <TextButton label="关闭" onPress={onClose} />
        </View>

        <View style={{ flexDirection: 'row', gap: 28 }}>
          {/* 左栏：模块状态和持续震动 */}
          <View style={{ flex: 1, gap: 12 }}>
            <View style={{ gap: 6 }}>
              <InfoRow
                k="原生模块"
                v={isNativeVibratorAvailable ? '已加载' : '未加载：装的是旧版本，需要重新构建 App'}
                color={isNativeVibratorAvailable ? colors.accent : colors.red}
              />
              <InfoRow
                k="调强度"
                v={amplitudeControl ? '支持' : '不支持：这类手机暂不支持，强度会被当作开 / 关'}
                color={amplitudeControl ? colors.accent : colors.amber}
              />
            </View>

            <SectionTitle>持续震动 · 直接设马达值</SectionTitle>
            <Text selectable style={{ color: colors.text, fontFamily: mono, fontSize: 32, fontVariant: ['tabular-nums'] }}>
              {amplitude}
              <Text style={{ color: colors.dim, fontSize: 14 }}>
                {' '}
                / {MAX_AMPLITUDE} · {percent}%
              </Text>
            </Text>
            <Host matchContents={{ vertical: true }} colorScheme="light" seedColor={colors.accent} style={{ alignSelf: 'stretch' }}>
              <Slider value={amplitude} min={0} max={MAX_AMPLITUDE} onValueChange={(v) => setAmplitude(Math.round(v))} />
            </Host>
            <TextButton
              primary
              label={running ? '停止持续震动' : '开始持续震动'}
              onPress={toggleRunning}
              disabled={!isNativeVibratorAvailable}
            />
          </View>

          {/* 右栏：预设 */}
          <View style={{ flex: 1, gap: 12 }}>
            <SectionTitle>预设 · 和 PC 下发的一样，强度按曲线换算</SectionTitle>
            <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 10 }}>
              {PRESET_NAMES.map((name) => (
                <PresetButton key={name} name={name} active={playing?.label === name} onPress={() => playPreset(name)} />
              ))}
            </View>
            <View style={{ flexDirection: 'row', alignItems: 'center', gap: 12 }}>
              <Text selectable style={{ flex: 1, color: playing ? colors.amber : colors.dim, fontFamily: mono, fontSize: 13 }}>
                {playing ? `正在播 ${playing.label}${playing.loop ? ' · 循环' : ''}` : '没有在播的预设'}
              </Text>
              <TextButton label="停止" onPress={() => stopVibration('测试面板')} disabled={!playing} />
            </View>
            <Text style={{ color: colors.dim, fontSize: 12, lineHeight: 18 }}>
              关闭面板或切到后台会停止持续震动。PC 发来的震动会打断这里的震动。
            </Text>
          </View>
        </View>
      </ScrollView>
    </View>
  );
}
