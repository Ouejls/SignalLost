import { memo } from 'react';
import { Text, View } from 'react-native';
import Svg, { Line, Path } from 'react-native-svg';

import type { GaugeWidget as GaugeDef } from '../../net/protocol';
import { colors, levelColor, mono, type Level } from '../../theme';
import { Frame } from './frame';

const SIZE = 132;
const STROKE = 8;
const R = SIZE / 2 - STROKE / 2 - 4;
const C = SIZE / 2;
// 从左下（135°）顺时针扫 270° 到右下
const START = 135;
const SWEEP = 270;

function point(deg: number, radius = R): { x: number; y: number } {
  const a = (deg * Math.PI) / 180;
  return { x: C + radius * Math.cos(a), y: C + radius * Math.sin(a) };
}

function arc(from: number, to: number): string {
  const p1 = point(from);
  const p2 = point(to);
  const large = to - from > 180 ? 1 : 0;
  return `M ${p1.x} ${p1.y} A ${R} ${R} 0 ${large} 1 ${p2.x} ${p2.y}`;
}

/**
 * 阈值方向协议里没写。两个阈值都有时：crit < warn 表示越低越危险（如氧气），否则越高越危险；
 * 只有一个阈值时：落在量程下半段算越低越危险，上半段算越高越危险。
 */
export function gaugeLevel(value: number, min: number, max: number, warn?: number, crit?: number): Level {
  const hasWarn = typeof warn === 'number';
  const hasCrit = typeof crit === 'number';
  if (!hasWarn && !hasCrit) return 'ok';
  const lowIsBad = hasWarn && hasCrit ? crit < warn : ((hasWarn ? warn : crit) as number) < (min + max) / 2;
  const beyond = (t: number | undefined) => typeof t === 'number' && (lowIsBad ? value <= t : value >= t);
  if (beyond(crit)) return 'crit';
  if (beyond(warn)) return 'warn';
  return 'ok';
}

function formatValue(v: number): string {
  if (Number.isInteger(v) || Math.abs(v) >= 100) return String(Math.round(v));
  return v.toFixed(1);
}

export const GaugeWidget = memo(function GaugeWidget({ def }: { def: GaugeDef }) {
  const min = typeof def.min === 'number' ? def.min : 0;
  const max = typeof def.max === 'number' && def.max > min ? def.max : min + 1;
  const value = typeof def.value === 'number' ? def.value : min;
  const fraction = Math.min(1, Math.max(0, (value - min) / (max - min)));
  const level = gaugeLevel(value, min, max, def.warn, def.crit);
  const color = levelColor[level];
  // 读数正常时用深色，进入警告或严重时才跟着变色
  const numberColor = level === 'ok' ? colors.text : color;
  const angleOf = (v: number) => START + SWEEP * Math.min(1, Math.max(0, (v - min) / (max - min)));

  const ticks: { at: number; color: string }[] = [];
  if (typeof def.warn === 'number') ticks.push({ at: angleOf(def.warn), color: colors.amber });
  if (typeof def.crit === 'number') ticks.push({ at: angleOf(def.crit), color: colors.red });

  return (
    <Frame label={def.label} code={def.id} disabled={def.enabled === false}>
      <View style={{ alignItems: 'center' }}>
        <View style={{ width: SIZE, height: SIZE }}>
          <Svg width={SIZE} height={SIZE}>
            <Path d={arc(START, START + SWEEP)} stroke={colors.faint} strokeWidth={STROKE} strokeLinecap="round" fill="none" />
            {fraction > 0.002 ? (
              <Path
                d={arc(START, START + SWEEP * fraction)}
                stroke={color}
                strokeWidth={STROKE}
                strokeLinecap="round"
                fill="none"
              />
            ) : null}
            {ticks.map((tick) => {
              const inner = point(tick.at, R + STROKE / 2 + 1);
              const outer = point(tick.at, R + STROKE / 2 + 5);
              return (
                <Line
                  key={tick.color}
                  x1={inner.x}
                  y1={inner.y}
                  x2={outer.x}
                  y2={outer.y}
                  stroke={tick.color}
                  strokeWidth={2}
                />
              );
            })}
          </Svg>
          <View
            style={{ position: 'absolute', top: 0, left: 0, right: 0, bottom: 0, alignItems: 'center', justifyContent: 'center' }}
          >
            <Text
              selectable
              style={{ color: numberColor, fontFamily: mono, fontSize: 28, fontVariant: ['tabular-nums'] }}
            >
              {formatValue(value)}
            </Text>
            {def.unit ? <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 12 }}>{def.unit}</Text> : null}
          </View>
        </View>
      </View>
    </Frame>
  );
});
