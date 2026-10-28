import { memo } from 'react';
import { Text, View } from 'react-native';

import type { LogWidget as LogDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { Frame } from './frame';

const LINE_HEIGHT = 18;
const DEFAULT_LINES = 6;

/** 滚动日志：最新一行在最下面，高度按 lines 固定，追加时布局不跳 */
export const LogWidget = memo(function LogWidget({ def, lines }: { def: LogDef; lines: string[] }) {
  const rows = typeof def.lines === 'number' && def.lines > 0 ? Math.floor(def.lines) : DEFAULT_LINES;
  return (
    <Frame label={def.label} code={def.id} disabled={def.enabled === false}>
      <View style={{ height: rows * LINE_HEIGHT, justifyContent: 'flex-end', overflow: 'hidden' }}>
        {lines.map((line, i) => (
          <Text
            key={i}
            selectable
            numberOfLines={1}
            style={{
              color: i === lines.length - 1 ? colors.text : colors.dim,
              fontFamily: mono,
              fontSize: 12,
              lineHeight: LINE_HEIGHT,
            }}
          >
            {'› '}
            {line}
          </Text>
        ))}
      </View>
    </Frame>
  );
});
