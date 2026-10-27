import { useEffect, useRef } from 'react';
import { Animated, Easing } from 'react-native';

import { connection } from '../net/connection';
import { warnNet, warnOnce } from '../net/net-log';
import type { FxKind } from '../net/protocol';
import { colors } from '../theme';

const KINDS: readonly FxKind[] = ['glitch', 'flash', 'blackout', 'shake'];

/** 全屏特效层。这一阶段只做 flash；ms 为 0 表示持续到下一条 fx */
export function FxLayer() {
  const opacity = useRef(new Animated.Value(0)).current;

  useEffect(() => {
    const clear = () => {
      opacity.stopAnimation();
      opacity.setValue(0);
    };
    const offMessages = connection.subscribe((msg) => {
      if (msg.t !== 'fx') return;
      const { kind, ms } = msg.d;
      // 任何新的 fx 都结束上一条
      clear();
      if (!KINDS.includes(kind)) {
        warnNet(`未知的 fx "${String(kind)}"，已忽略`);
        return;
      }
      if (kind !== 'flash') {
        warnOnce(`fx.${kind}`, `fx ${kind} 暂未实现，已忽略`);
        return;
      }
      const duration = typeof ms === 'number' && ms > 0 ? ms : 0;
      console.log(`[FX] flash ${duration > 0 ? `${duration}ms` : '持续到下一条 fx'}`);
      if (duration === 0) {
        opacity.setValue(0.85);
        return;
      }
      opacity.setValue(1);
      Animated.timing(opacity, {
        toValue: 0,
        duration,
        easing: Easing.out(Easing.quad),
        useNativeDriver: true,
      }).start();
    });
    // 断线时清掉持续中的特效
    const offState = connection.subscribeState(() => {
      if (connection.getState().status !== 'online') clear();
    });
    return () => {
      offMessages();
      offState();
    };
  }, [opacity]);

  return (
    <Animated.View
      style={{
        position: 'absolute',
        top: 0,
        left: 0,
        right: 0,
        bottom: 0,
        backgroundColor: colors.flash,
        opacity,
        pointerEvents: 'none',
      }}
    />
  );
}
