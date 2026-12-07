import { useEffect, useSyncExternalStore } from 'react';
import { ScrollView, Text, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { useLinkState } from '../net/hooks';
import type { Widget } from '../net/protocol';
import { selectPhoneLanguage, usePhoneLanguage } from '../ui/phone-language';
import { colors, mono } from '../theme';
import { getDashboard, subscribeDashboard } from './dashboard-store';
import { isScrollLocked, subscribeScrollLock } from './scroll-lock';
import { ButtonWidget } from './widgets/button-widget';
import { GaugeWidget } from './widgets/gauge-widget';
import { LedWidget } from './widgets/led-widget';
import { LogWidget } from './widgets/log-widget';
import { PadWidget } from './widgets/pad-widget';
import { SliderWidget } from './widgets/slider-widget';
import { SwitchWidget } from './widgets/switch-widget';
import { TextWidget } from './widgets/text-widget';
import { UnsupportedWidget } from './widgets/unsupported-widget';

const NO_LINES: string[] = [];
/** 横屏四列网格（协议规定） */
const COLUMNS = 4;

function spanOf(def: Widget): number {
  const span = Math.floor(def.span ?? 1);
  return Number.isFinite(span) ? Math.min(COLUMNS, Math.max(1, span)) : 1;
}

function renderWidget(def: Widget, lines: string[] | undefined) {
  switch (def.type) {
    case 'text':
      return <TextWidget def={def} />;
    case 'button':
      return <ButtonWidget def={def} />;
    case 'led':
      return <LedWidget def={def} />;
    case 'gauge':
      return <GaugeWidget def={def} />;
    case 'log':
      return <LogWidget def={def} lines={lines ?? NO_LINES} />;
    case 'pad':
      return <PadWidget def={def} />;
    case 'slider':
      return <SliderWidget def={def} />;
    case 'switch':
      return <SwitchWidget def={def} />;
    default:
      return <UnsupportedWidget def={def} />;
  }
}

/** 顶部状态条：链路指示、往返延迟和当前界面 id（右侧留给调试按钮） */
function StatusBarRow({ screenId }: { screenId: string | undefined }) {
  const link = useLinkState();
  return (
    <View style={{ height: 30, flexDirection: 'row', alignItems: 'center', gap: 8, paddingHorizontal: 5 }}>
      <View style={{ width: 8, height: 8, backgroundColor: colors.accent }} />
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11, letterSpacing: 1 }}>
        LINK {link.rttMs === null ? '--' : `${link.rttMs}ms`}
        {screenId ? `  ·  ${screenId.toUpperCase()}` : ''}
      </Text>
    </View>
  );
}

/** 收到 screen 后整屏替换，控件按 span 排成四列网格 */
export function Dashboard() {
  const state = useSyncExternalStore(subscribeDashboard, getDashboard);
  const scrollLocked = useSyncExternalStore(subscribeScrollLock, isScrollLocked);
  const insets = useSafeAreaInsets();
  const { screen } = state;
  const { t } = usePhoneLanguage();
  useEffect(() => {
    if (screen?.id !== 'ark-standby') return;
    if (state.widgets['language-zh']) selectPhoneLanguage(true);
    if (state.widgets['language-en']) selectPhoneLanguage(false);
  }, [screen, state.widgets]);
  const sides = { paddingLeft: insets.left + 10, paddingRight: insets.right + 10 };

  return (
    <View style={{ flex: 1, backgroundColor: colors.bg }}>
      <View style={{ paddingTop: insets.top + 4, ...sides }}>
        <StatusBarRow screenId={screen?.id} />
      </View>
      {!screen ? (
        <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center' }}>
          <Text style={{ color: colors.dim, fontFamily: mono }}>{t('等待 PC 下发界面…')}</Text>
        </View>
      ) : screen.touch ? (
        <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center' }}>
          <Text style={{ color: colors.dim, fontFamily: mono }}>{t('全屏触摸区（暂未实现）')}</Text>
        </View>
      ) : (
        <ScrollView
          scrollEnabled={!scrollLocked}
          contentContainerStyle={{
            ...sides,
            paddingTop: 4,
            paddingBottom: insets.bottom + 16,
          }}
        >
          <View style={{ flexDirection: 'row', flexWrap: 'wrap' }}>
            {state.order.map((id) => {
              const def = state.widgets[id];
              return (
                <View key={id} style={{ width: `${(spanOf(def) / COLUMNS) * 100}%`, padding: 5 }}>
                  {renderWidget(def, state.logs[id])}
                </View>
              );
            })}
          </View>
        </ScrollView>
      )}
    </View>
  );
}
