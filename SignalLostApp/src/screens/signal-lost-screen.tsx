import { useEffect, useRef } from 'react';
import { Animated, Easing, Text, View } from 'react-native';

import { wsUrl } from '../net/connect-url';
import { connection } from '../net/connection';
import { useLinkState } from '../net/hooks';
import { colors, mono } from '../theme';
import { TextButton } from '../ui/text-button';
import { useNow } from '../use-now';

/** 断线后自动重连期间显示 */
export function SignalLostScreen() {
  const link = useLinkState();
  const now = useNow(link.retryAt !== null);
  const flicker = useRef(new Animated.Value(1)).current;

  useEffect(() => {
    const loop = Animated.loop(
      Animated.sequence([
        Animated.timing(flicker, { toValue: 0.35, duration: 900, easing: Easing.inOut(Easing.quad), useNativeDriver: true }),
        Animated.timing(flicker, { toValue: 1, duration: 900, easing: Easing.inOut(Easing.quad), useNativeDriver: true }),
      ]),
    );
    loop.start();
    return () => loop.stop();
  }, [flicker]);

  const status = link.handshaking
    ? '已连上，正在握手…'
    : link.retryAt !== null
      ? `${Math.max(0, (link.retryAt - now) / 1000).toFixed(1)} 秒后重试`
      : '正在重新连接…';

  return (
    <View style={{ flex: 1, backgroundColor: colors.bg, alignItems: 'center', justifyContent: 'center', padding: 24, gap: 10 }}>
      <Animated.Text style={{ color: colors.red, fontSize: 40, letterSpacing: 10, opacity: flicker }}>信号丢失</Animated.Text>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 13, letterSpacing: 6 }}>SIGNAL LOST</Text>
      <View style={{ width: 40, height: 3, backgroundColor: colors.red, marginVertical: 6 }} />
      <Text style={{ color: colors.text, fontFamily: mono, fontSize: 15 }}>{status}</Text>
      {link.target ? (
        <Text selectable style={{ color: colors.dim, fontFamily: mono, fontSize: 12 }}>
          {wsUrl(link.target)}
        </Text>
      ) : null}
      <Text selectable style={{ color: colors.dim, fontFamily: mono, fontSize: 12, textAlign: 'center' }}>
        已重试 {link.attempt} 次{link.reason ? ` · ${link.reason}` : ''}
      </Text>
      <View style={{ height: 8 }} />
      <TextButton label="重新配对" onPress={() => connection.disconnect()} />
    </View>
  );
}
