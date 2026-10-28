import { useState, useSyncExternalStore } from 'react';
import { Pressable, ScrollView, Text, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { wsUrl } from '../net/connect-url';
import type { LinkState } from '../net/connection';
import { useHistory, useLinkState } from '../net/hooks';
import { truncate } from '../net/net-log';
import { colors, mono } from '../theme';
import { TextButton } from '../ui/text-button';
import { getPlaying, subscribeVibration } from '../vibration/vibrator';
import { VibrationLab } from './vibration-lab';

const STATUS_TEXT: Record<LinkState['status'], string> = {
  idle: '未连接',
  connecting: '连接中',
  online: '在线',
  lost: '信号丢失，重连中',
  failed: '被拒绝',
};

const STATUS_COLOR: Record<LinkState['status'], string> = {
  idle: colors.dim,
  connecting: colors.amber,
  online: colors.accent,
  lost: colors.red,
  failed: colors.red,
};

function clock(at: number): string {
  const d = new Date(at);
  const pad = (n: number, width = 2) => String(n).padStart(width, '0');
  return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}.${pad(d.getMilliseconds(), 3)}`;
}

function Row({ k, v, color }: { k: string; v: string; color?: string }) {
  return (
    <View style={{ flexDirection: 'row', gap: 8 }}>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11, width: 32 }}>{k}</Text>
      <Text selectable style={{ flex: 1, color: color ?? colors.text, fontFamily: mono, fontSize: 11 }}>
        {v}
      </Text>
    </View>
  );
}

function DebugPanel({ onOpenLab }: { onOpenLab: () => void }) {
  const link = useLinkState();
  const history = useHistory();
  const playing = useSyncExternalStore(subscribeVibration, getPlaying);

  return (
    <View
      style={{
        marginTop: 6,
        width: 440,
        maxWidth: '100%',
        backgroundColor: colors.overlay,
        borderWidth: 1,
        borderColor: colors.border,
        borderRadius: 2,
        padding: 10,
        gap: 4,
        boxShadow: '0 2px 8px rgba(0, 0, 0, 0.12)',
      }}
    >
      <Row
        k="状态"
        v={`${STATUS_TEXT[link.status]}${link.handshaking ? '（握手中）' : ''}`}
        color={STATUS_COLOR[link.status]}
      />
      <Row k="地址" v={link.target ? wsUrl(link.target) : '—'} />
      <Row k="延迟" v={link.rttMs === null ? '—' : `${link.rttMs} ms`} />
      <Row k="重连" v={`已重试 ${link.attempt} 次${link.reason ? ` · ${link.reason}` : ''}`} />
      <Row k="采样" v={`motion ${link.motionHz}Hz · touch ${link.touchHz}Hz`} />
      <Row
        k="震动"
        v={playing ? `${playing.label} · prio ${playing.prio}${playing.loop ? ' · 循环' : ''}` : '—'}
        color={playing ? colors.amber : undefined}
      />
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11, marginTop: 6 }}>
        最近 {history.length} 条收发（不含心跳和高频消息）
      </Text>
      <ScrollView style={{ maxHeight: 110 }}>
        {history.map((entry) => (
          <Text
            key={entry.id}
            selectable
            numberOfLines={2}
            style={{ color: entry.dir === '←' ? colors.accent : colors.text, fontFamily: mono, fontSize: 10, marginTop: 2 }}
          >
            {clock(entry.at)} {entry.dir} {entry.t} {String(entry.s)}{' '}
            <Text style={{ color: colors.dim }}>{truncate(JSON.stringify(entry.d) ?? '', 120)}</Text>
          </Text>
        ))}
      </ScrollView>
      <View style={{ marginTop: 6 }}>
        <TextButton label="震动测试" onPress={onOpenLab} />
      </View>
    </View>
  );
}

/** 右上角的调试开关：连接状态、往返延迟、最近 20 条收发消息，以及震动测试入口 */
export function DebugOverlay() {
  const [open, setOpen] = useState(false);
  const [lab, setLab] = useState(false);
  const insets = useSafeAreaInsets();
  if (lab) return <VibrationLab onClose={() => setLab(false)} />;
  return (
    <View
      style={{
        position: 'absolute',
        top: insets.top + 6,
        left: insets.left + 8,
        right: insets.right + 8,
        alignItems: 'flex-end',
        pointerEvents: 'box-none',
      }}
    >
      <Pressable
        onPress={() => setOpen((o) => !o)}
        hitSlop={8}
        accessibilityRole="button"
        accessibilityLabel="调试叠加层"
        style={{
          height: 26,
          paddingHorizontal: 8,
          justifyContent: 'center',
          borderWidth: 1,
          borderRadius: 2,
          borderColor: open ? colors.accent : colors.border,
          backgroundColor: colors.overlay,
        }}
      >
        <Text style={{ color: open ? colors.accent : colors.dim, fontFamily: mono, fontSize: 11 }}>
          {open ? '× DBG' : 'DBG'}
        </Text>
      </Pressable>
      {open ? <DebugPanel onOpenLab={() => setLab(true)} /> : null}
    </View>
  );
}
