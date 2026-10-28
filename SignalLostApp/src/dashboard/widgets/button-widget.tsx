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

  // 来电界面的按钮是实心主色胶囊，其他是细线框
  const solid = incoming && enabled;
  return (
    <Pressable
      disabled={!enabled}
      onPressIn={() => press(1)}
      onPressOut={() => press(0)}
      accessibilityRole="button"
      accessibilityState={{ disabled: !enabled }}
      style={{
        flex: 1,
        minHeight: incoming ? 64 : 56,
        alignItems: 'center',
        justifyContent: 'center',
        paddingHorizontal: 16,
        borderWidth: 1,
        borderColor: enabled ? colors.accent : colors.border,
        borderRadius: incoming ? 32 : 2,
        backgroundColor: solid
          ? pressed
            ? colors.text
            : colors.accent
          : pressed
            ? colors.accentPressed
            : enabled
              ? colors.accentSoft
              : colors.panel,
        opacity: enabled ? 1 : 0.5,
      }}
    >
      <Text
        style={{
          color: solid ? colors.panel : enabled ? colors.accent : colors.dim,
          fontFamily: mono,
          fontSize: incoming ? 22 : 15,
          letterSpacing: 2,
          textAlign: 'center',
        }}
      >
        {def.label ?? def.id}
      </Text>
    </Pressable>
  );
});
