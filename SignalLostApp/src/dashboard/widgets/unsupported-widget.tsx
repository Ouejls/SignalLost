import { Text } from 'react-native';

import type { Widget } from '../../net/protocol';
import { usePhoneLanguage } from '../../ui/phone-language';
import { colors, mono } from '../../theme';
import { Frame } from './frame';

/** 协议里有、这一阶段还没实现的控件（bar、wave、knob） */
export function UnsupportedWidget({ def }: { def: Widget }) {
  const { t } = usePhoneLanguage();
  return (
    <Frame label={def.label} code={def.id} style={{ borderStyle: 'dashed' }}>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 12 }}>[{def.type}] {t('暂未实现')}</Text>
    </Frame>
  );
}
