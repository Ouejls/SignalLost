import { memo } from 'react';
import { Text } from 'react-native';

import type { TextWidget as TextDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { Frame } from './frame';

export const TextWidget = memo(function TextWidget({ def, incoming }: { def: TextDef; incoming: boolean }) {
  const disabled = def.enabled === false;
  if (incoming) {
    // 来电界面：没有面板，大字居中
    return (
      <Text
        selectable
        style={{
          color: colors.text,
          fontFamily: def.mono ? mono : undefined,
          fontSize: 28,
          textAlign: 'center',
          letterSpacing: 2,
          paddingVertical: 16,
          opacity: disabled ? 0.45 : 1,
        }}
      >
        {def.value ?? ''}
      </Text>
    );
  }
  return (
    <Frame label={def.label} code={def.id} disabled={disabled}>
      <Text
        selectable
        style={{
          color: colors.text,
          fontFamily: def.mono ? mono : undefined,
          fontSize: def.mono ? 22 : 18,
          fontVariant: ['tabular-nums'],
        }}
      >
        {def.value ?? ''}
      </Text>
    </Frame>
  );
});
