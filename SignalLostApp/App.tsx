import { useKeepAwake } from 'expo-keep-awake';
import { StatusBar } from 'expo-status-bar';
import { useEffect } from 'react';
import { AppState, View } from 'react-native';
import { SafeAreaProvider } from 'react-native-safe-area-context';

import { Dashboard } from './src/dashboard/dashboard';
import { startDashboard } from './src/dashboard/dashboard-store';
import { DebugOverlay } from './src/debug/debug-overlay';
import { FxLayer } from './src/fx/fx-layer';
import { connection } from './src/net/connection';
import { useLinkStatus } from './src/net/hooks';
import { startMotionSender } from './src/net/motion-sender';
import { ConnectScreen } from './src/screens/connect-screen';
import { SignalLostScreen } from './src/screens/signal-lost-screen';
import { colors } from './src/theme';
import { startVibration } from './src/vibration/vibrator';

function Main() {
  const status = useLinkStatus();
  if (status === 'online') return <Dashboard />;
  if (status === 'lost') return <SignalLostScreen />;
  return <ConnectScreen />;
}

export default function App() {
  useKeepAwake();

  useEffect(() => {
    // 先订阅再连接，握手后紧跟着到的 screen 不会漏掉
    const unsubscribers = [startDashboard(), startVibration(), startMotionSender()];
    const appState = AppState.addEventListener('change', connection.handleAppState);
    connection.resume();
    return () => {
      for (const off of unsubscribers) off();
      appState.remove();
    };
  }, []);

  return (
    <SafeAreaProvider>
      <View style={{ flex: 1, backgroundColor: colors.bg }}>
        <Main />
        <FxLayer />
        <DebugOverlay />
      </View>
      {/* 横屏下隐藏系统状态栏，多留一点纵向空间 */}
      <StatusBar style="dark" hidden />
    </SafeAreaProvider>
  );
}
