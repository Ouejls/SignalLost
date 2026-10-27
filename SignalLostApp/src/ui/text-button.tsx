import { Pressable, Text } from 'react-native';

import { colors, mono } from '../theme';

/** 连接、信号丢失、扫码界面用的按钮（仪表盘里的 button 控件见 dashboard/widgets） */
export function TextButton({
  label,
  onPress,
  primary,
  disabled,
}: {
  label: string;
  onPress: () => void;
  primary?: boolean;
  disabled?: boolean;
}) {
  return (
    <Pressable
      onPress={onPress}
      disabled={disabled}
      accessibilityRole="button"
      style={({ pressed }) => ({
        minHeight: 48,
        paddingHorizontal: 20,
        alignItems: 'center',
        justifyContent: 'center',
        borderWidth: 1,
        borderRadius: 6,
        borderColor: primary ? colors.cyan : colors.border,
        backgroundColor: pressed ? 'rgba(63, 208, 212, 0.2)' : primary ? 'rgba(63, 208, 212, 0.08)' : 'rgba(5, 8, 10, 0.8)',
        opacity: disabled ? 0.5 : 1,
      })}
    >
      <Text style={{ color: primary ? colors.cyan : colors.text, fontFamily: mono, fontSize: 15, letterSpacing: 1 }}>
        {label}
      </Text>
    </Pressable>
  );
}
