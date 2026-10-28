import type { ReactNode } from 'react';
import { Text, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, mono } from '../../theme';

const CORNER = 8;

/** 面板角上的定位角标（左上、右下各一个） */
function Corner({ at }: { at: 'topLeft' | 'bottomRight' }) {
  const topLeft = at === 'topLeft';
  return (
    <View
      style={{
        position: 'absolute',
        width: CORNER,
        height: CORNER,
        top: topLeft ? -1 : undefined,
        left: topLeft ? -1 : undefined,
        bottom: topLeft ? undefined : -1,
        right: topLeft ? undefined : -1,
        borderColor: colors.text,
        borderTopWidth: topLeft ? 2 : 0,
        borderLeftWidth: topLeft ? 2 : 0,
        borderBottomWidth: topLeft ? 0 : 2,
        borderRightWidth: topLeft ? 0 : 2,
        pointerEvents: 'none',
      }}
    />
  );
}

/** 控件外框：白色面板 + 细线框；左上是标签，右上是控件 id（等宽小字），两个角上有定位角标 */
export function Frame({
  label,
  code,
  disabled,
  style,
  children,
}: {
  label?: string;
  /** 控件 id，显示成右上角的小字代号 */
  code?: string;
  disabled?: boolean;
  style?: StyleProp<ViewStyle>;
  children: ReactNode;
}) {
  return (
    <View
      style={[
        {
          flex: 1,
          backgroundColor: colors.panel,
          borderColor: colors.border,
          borderWidth: 1,
          borderRadius: 2,
          padding: 12,
          gap: 8,
          opacity: disabled ? 0.45 : 1,
        },
        style,
      ]}
    >
      <Corner at="topLeft" />
      <Corner at="bottomRight" />
      {label || code ? (
        <View style={{ flexDirection: 'row', alignItems: 'center', gap: 6 }}>
          <View style={{ width: 3, height: 11, backgroundColor: colors.accent }} />
          <Text style={{ flex: 1, color: colors.dim, fontSize: 11, letterSpacing: 1 }} numberOfLines={1}>
            {label ?? ''}
          </Text>
          {code ? (
            <Text style={{ color: colors.dim, opacity: 0.6, fontFamily: mono, fontSize: 9, letterSpacing: 1 }} numberOfLines={1}>
              {code.toUpperCase()}
            </Text>
          ) : null}
        </View>
      ) : null}
      {children}
    </View>
  );
}
