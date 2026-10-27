import { memo, useState } from 'react';
import { Pressable, Text } from 'react-native';

import { connection } from '../../net/connection';
import type { ButtonWidget as ButtonDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { playTick } from '../../vibration/vibrator';

/** 按下发 v=1，松开发 v=0；先在本地更新显示并播 tick，再发 input */
export const ButtonWidget = memo(function ButtonWidget({ def, incoming }: { def: ButtonDef; incoming: boolean }) {
  const enabled = def.enabled !== false;
  const [pressed, setPressed] = useState(false);

  const press = (v: 0 | 1) => {
    setPressed(v === 1);
    playTick();
    connection.send('input', { w: def.id, v });
  };

  const accent = enabled ? colors.cyan : colors.dim;
  return (
    <Pressable
      disabled={!enabled}
      onPressIn={() => press(1)}
      onPressOut={() => press(0)}
      accessibilityRole="button"
      accessibilityState={{ disabled: !enabled }}
      style={{
        flex: 1,
        minHeight: incoming ? 72 : 56,
        alignItems: 'center',
        justifyContent: 'center',
        paddingHorizontal: 16,
        borderWidth: 1,
        borderColor: pressed ? colors.text : accent,
        borderRadius: incoming ? 36 : 6,
        backgroundColor: pressed ? 'rgba(63, 208, 212, 0.28)' : enabled ? 'rgba(63, 208, 212, 0.08)' : colors.panel,
        boxShadow: enabled && (incoming || pressed) ? '0 0 16px rgba(63, 208, 212, 0.45)' : undefined,
        opacity: enabled ? 1 : 0.5,
      }}
    >
      <Text
        style={{
          color: enabled ? (pressed ? colors.text : colors.cyan) : colors.dim,
          fontFamily: mono,
          fontSize: incoming ? 24 : 16,
          letterSpacing: 2,
          textAlign: 'center',
        }}
      >
        {def.label ?? def.id}
      </Text>
    </Pressable>
  );
});
