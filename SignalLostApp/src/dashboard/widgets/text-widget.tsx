import { memo } from 'react';
import { Text } from 'react-native';

import type { TextWidget as TextDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { Frame } from './frame';

export const TextWidget = memo(function TextWidget({ def }: { def: TextDef }) {
  const disabled = def.enabled === false;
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
