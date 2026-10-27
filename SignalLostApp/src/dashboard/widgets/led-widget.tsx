import { memo, useEffect, useRef } from 'react';
import { Animated, Easing, Text, View } from 'react-native';

import type { LedState, LedWidget as LedDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { Frame } from './frame';

const LED_COLORS: Record<LedState, string> = {
  off: colors.faint,
  ok: colors.cyan,
  warn: colors.amber,
  crit: colors.red,
  blink: colors.red,
};

export const LedWidget = memo(function LedWidget({ def }: { def: LedDef }) {
  const state: LedState = def.value ?? 'off';
  const color = LED_COLORS[state] ?? colors.faint;
  const opacity = useRef(new Animated.Value(1)).current;

  useEffect(() => {
    if (state !== 'blink') {
      opacity.setValue(1);
      return;
    }
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(opacity, { toValue: 0.15, duration: 350, easing: Easing.linear, useNativeDriver: true }),
        Animated.timing(opacity, { toValue: 1, duration: 350, easing: Easing.linear, useNativeDriver: true }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [state, opacity]);

  return (
    <Frame label={def.label} disabled={def.enabled === false}>
      <View style={{ flex: 1, flexDirection: 'row', alignItems: 'center', gap: 12 }}>
        <Animated.View
          style={{
            width: 18,
            height: 18,
            borderRadius: 9,
            backgroundColor: color,
            opacity,
            boxShadow: state === 'off' ? undefined : `0 0 12px ${color}`,
          }}
        />
        <Text style={{ color: state === 'off' ? colors.dim : color, fontFamily: mono, fontSize: 14, letterSpacing: 2 }}>
          {state.toUpperCase()}
        </Text>
      </View>
    </Frame>
  );
});
