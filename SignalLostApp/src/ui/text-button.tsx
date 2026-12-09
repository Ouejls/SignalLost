import { Pressable, Text } from 'react-native';

import { colors, mono } from '../theme';

/** 连接、信号丢失、扫码界面用的按钮（仪表盘里的 button 控件见 dashboard/widgets） */
export function TextButton({
  label,
  onPress,
  primary,
  selected,
  disabled,
}: {
  label: string;
  onPress: () => void;
  primary?: boolean;
  selected?: boolean;
  disabled?: boolean;
}) {
  return (
    <Pressable
      onPress={onPress}
      disabled={disabled}
      accessibilityRole="button"
      accessibilityState={{ disabled: !!disabled, selected }}
      style={({ pressed }) => ({
        minHeight: 44,
        paddingHorizontal: 20,
        alignItems: 'center',
        justifyContent: 'center',
        borderWidth: 1,
        borderRadius: 2,
        borderColor: primary ? colors.accent : colors.border,
        backgroundColor: pressed ? colors.accentPressed : primary ? colors.accentSoft : colors.panel,
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <Text style={{ color: primary ? colors.accent : colors.text, fontFamily: mono, fontSize: 15, letterSpacing: 1 }}>
        {label}
      </Text>
    </Pressable>
  );
}
