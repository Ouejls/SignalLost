import { Host, Slider } from '@expo/ui';
import { memo, useEffect, useState } from 'react';
import { Text } from 'react-native';

import { sendDragInput } from '../../net/input-sender';
import type { SliderWidget as SliderDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { playTick } from '../../vibration/vibrator';
import { Frame } from './frame';

function clamp01(v: number): number {
  return Math.min(1, Math.max(0, v));
}

/** 值 0–1，按 steps 分格（0 为连续） */
function quantize(v: number, steps: number): number {
  return steps > 0 ? Math.round(clamp01(v) * steps) / steps : Math.round(clamp01(v) * 1000) / 1000;
}

/**
 * 滑杆：先在本地更新显示，再发 input（拖动中最多 10Hz，见 input-sender）。
 * 分格的滑杆每跨一格播一次 tick；连续滑杆不播，免得一路震个不停
 */
export const SliderWidget = memo(function SliderWidget({ def }: { def: SliderDef }) {
  const enabled = def.enabled !== false;
  const steps = typeof def.steps === 'number' && def.steps > 0 ? Math.floor(def.steps) : 0;
  const [value, setValue] = useState(() => quantize(def.value ?? 0, steps));

  // PC 每次用 set 碰到这个控件都以 PC 的值为准（PC 不同意时会把值改回去）
  useEffect(() => {
    setValue(quantize(def.value ?? 0, steps));
  }, [def, steps]);

  const onChange = (raw: number) => {
    const next = quantize(raw, steps);
    if (next === value) return;
    if (steps > 0) playTick();
    setValue(next);
    sendDragInput(def.id, next);
  };

  return (
    <Frame label={def.label} code={def.id} disabled={!enabled}>
      <Text
        selectable
        style={{ color: enabled ? colors.text : colors.dim, fontFamily: mono, fontSize: 22, fontVariant: ['tabular-nums'] }}
      >
        {value.toFixed(2)}
      </Text>
      <Host matchContents={{ vertical: true }} colorScheme="light" seedColor={colors.accent} style={{ alignSelf: 'stretch' }}>
        <Slider
          value={value}
          min={0}
          max={1}
          step={steps > 0 ? 1 / steps : undefined}
          disabled={!enabled}
          onValueChange={onChange}
        />
      </Host>
    </Frame>
  );
});
