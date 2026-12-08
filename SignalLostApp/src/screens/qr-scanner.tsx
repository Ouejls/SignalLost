import { CameraView, useCameraPermissions, type BarcodeScanningResult } from 'expo-camera';
import { useEffect, useRef, useState } from 'react';
import { BackHandler, Linking, Text, View } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { parseConnectUrl, type Target } from '../net/connect-url';
import { usePhoneLanguage } from '../ui/phone-language';
import { colors, mono } from '../theme';
import { TextButton } from '../ui/text-button';

// 横屏高度有限，取景框小一点
const FRAME = 200;

/** 扫描游戏画面上的二维码：signallost://connect?host=…&port=…&code=… */
export function QrScanner({ onScanned, onCancel }: { onScanned: (target: Target) => void; onCancel: () => void }) {
  const { t } = usePhoneLanguage();
  const [permission, requestPermission] = useCameraPermissions();
  const insets = useSafeAreaInsets();
  const asked = useRef(false);
  const done = useRef(false);
  const [hint, setHint] = useState<string | null>(null);

  // Android 返回键关闭扫码
  useEffect(() => {
    const sub = BackHandler.addEventListener('hardwareBackPress', () => {
      onCancel();
      return true;
    });
    return () => sub.remove();
  }, [onCancel]);

  // 打开扫码时还没授权就直接弹系统授权框，只自动弹一次
  useEffect(() => {
    if (permission && !permission.granted && permission.canAskAgain && !asked.current) {
      asked.current = true;
      void requestPermission();
    }
  }, [permission, requestPermission]);

  const onBarcodeScanned = (result: BarcodeScanningResult) => {
    if (done.current) return;
    const target = parseConnectUrl(result.data);
    if (!target) {
      const text = t('扫描游戏大厅的二维码');
      setHint((prev) => (prev === text ? prev : text));
      return;
    }
    done.current = true;
    console.log(`[NET] 扫码：${result.data}`);
    onScanned(target);
  };

  if (!permission || !permission.granted) {
    const denied = permission !== null && !permission.canAskAgain;
    return (
      <View style={{ flex: 1, backgroundColor: colors.bg, alignItems: 'center', justifyContent: 'center', padding: 32, gap: 16 }}>
        <Text style={{ color: colors.text, fontSize: 16, textAlign: 'center' }}>
          {t(!permission ? '正在检查相机权限…' : '扫码需要使用相机')}
        </Text>
        {denied ? (
          <>
            <Text selectable style={{ color: colors.amber, textAlign: 'center' }}>
              {t('相机权限已被拒绝，请到系统设置里为 Signal Lost 打开相机权限')}
            </Text>
            <TextButton primary label={t('打开系统设置')} onPress={() => void Linking.openSettings()} />
          </>
        ) : permission ? (
          <TextButton primary label={t('允许使用相机')} onPress={() => void requestPermission()} />
        ) : null}
        <TextButton label={t('返回手动输入')} onPress={onCancel} />
      </View>
    );
  }

  return (
    <View style={{ flex: 1, backgroundColor: '#000' }}>
      <CameraView
        style={{ position: 'absolute', top: 0, left: 0, right: 0, bottom: 0 }}
        facing="back"
        barcodeScannerSettings={{ barcodeTypes: ['qr'] }}
        onBarcodeScanned={onBarcodeScanned}
      />
      <View style={{ flex: 1, alignItems: 'center', justifyContent: 'center', gap: 12 }}>
        <View
          style={{
            width: FRAME,
            height: FRAME,
            borderWidth: 2,
            borderColor: colors.accent,
            borderRadius: 2,
            boxShadow: '0 0 0 2000px rgba(0, 0, 0, 0.45)',
          }}
        />
        {/* 相机画面偏暗，提示文字用面板的浅色 */}
        <Text style={{ color: colors.panel, fontFamily: mono, fontSize: 13 }}>{t('对准电脑屏幕上的二维码')}</Text>
        {hint ? (
          <Text selectable style={{ color: colors.amber, fontFamily: mono, fontSize: 12, paddingHorizontal: 24, textAlign: 'center' }}>
            {hint}
          </Text>
        ) : null}
      </View>
      <View style={{ position: 'absolute', width: 160, right: insets.right + 24, bottom: insets.bottom + 24 }}>
        <TextButton label={t('取消')} onPress={onCancel} />
      </View>
    </View>
  );
}
