import type { ReactNode } from 'react';
import { Text, View, type StyleProp, type ViewStyle } from 'react-native';

import { colors, mono } from '../../theme';

/** 控件外框：深色面板 + 小号等宽标签 */
export function Frame({
  label,
  disabled,
  style,
  children,
}: {
  label?: string;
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
          borderRadius: 6,
          padding: 12,
          gap: 8,
          opacity: disabled ? 0.45 : 1,
        },
        style,
      ]}
    >
      {label ? (
        <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11, letterSpacing: 1 }} numberOfLines={1}>
          {label}
        </Text>
      ) : null}
      {children}
    </View>
  );
}
