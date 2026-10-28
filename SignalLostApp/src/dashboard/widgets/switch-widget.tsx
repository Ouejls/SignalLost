import { Host, Switch } from '@expo/ui';
import { memo, useEffect, useState } from 'react';
import { Text, View } from 'react-native';

import { connection } from '../../net/connection';
import type { SwitchWidget as SwitchDef } from '../../net/protocol';
import { colors, mono } from '../../theme';
import { playTick } from '../../vibration/vibrator';
import { Frame } from './frame';

/** 拨动开关：先在本地切换并播 tick，再发 input（true / false）；PC 不同意时用 set 改回去 */
export const SwitchWidget = memo(function SwitchWidget({ def }: { def: SwitchDef }) {
  const enabled = def.enabled !== false;
  const [on, setOn] = useState(def.value === true);

  // PC 每次用 set 碰到这个控件都以 PC 的值为准，值没变也要同步（本地可能已经拨过）
  useEffect(() => {
    setOn(def.value === true);
  }, [def]);

  const toggle = (next: boolean) => {
    setOn(next);
    playTick();
    connection.send('input', { w: def.id, v: next });
  };

  return (
    <Frame label={def.label} code={def.id} disabled={!enabled}>
      <View style={{ flex: 1, flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
        <Text style={{ color: on && enabled ? colors.accent : colors.dim, fontFamily: mono, fontSize: 18, letterSpacing: 2 }}>
          {on ? 'ON' : 'OFF'}
        </Text>
        <Host matchContents colorScheme="light" seedColor={colors.accent}>
          <Switch value={on} onValueChange={toggle} disabled={!enabled} />
        </Host>
      </View>
    </Frame>
  );
});
