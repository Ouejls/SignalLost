import { useCallback, useState } from 'react';
import { KeyboardAvoidingView, ScrollView, Text, TextInput, View, type TextInputProps } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { formatHost, isValidCode, normalizeCode, parseHostInput, wsUrl, type Target } from '../net/connect-url';
import { connection, type LinkState } from '../net/connection';
import { useLinkState } from '../net/hooks';
import { loadTarget } from '../net/saved-target';
import { colors, mono } from '../theme';
import { choosePairingLanguage, connectionReason, usePhoneLanguage } from '../ui/phone-language';
import { TextButton } from '../ui/text-button';
import { useNow } from '../use-now';
import { QrScanner } from './qr-scanner';

const ERROR_TEXT: Record<string, string> = {
  badCode: '配对码不对，请重新扫码或核对配对码',
  badProto: '协议版本不兼容，请更新 App 或游戏',
  replaced: '已被另一台终端顶替',
};

function Field({ label, ...props }: { label: string } & TextInputProps) {
  return (
    <View style={{ gap: 6 }}>
      <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 12, letterSpacing: 1 }}>{label}</Text>
      <TextInput
        placeholderTextColor={colors.placeholder}
        autoCorrect={false}
        style={{
          color: colors.text,
          fontFamily: mono,
          fontSize: 18,
          borderWidth: 1,
          borderColor: colors.border,
          borderRadius: 2,
          backgroundColor: colors.panel,
          paddingHorizontal: 12,
          paddingVertical: 8,
        }}
        {...props}
      />
    </View>
  );
}

function connectingText(link: LinkState, now: number, { en, t }: ReturnType<typeof usePhoneLanguage>): string {
  if (link.handshaking) return t('已连上，正在握手…');
  if (link.retryAt !== null) {
    const seconds = Math.max(0, (link.retryAt - now) / 1000).toFixed(1);
    const reason = connectionReason(link.reason ?? '连接失败', t);
    return en ? `${reason}. Retrying in ${seconds}s (attempt ${link.attempt}).`
      : `${reason}，${seconds} 秒后重试（已失败 ${link.attempt} 次）`;
  }
  return t('正在连接…');
}

/** 连接界面（横屏左右两栏）：扫码，或手动输入 IP 和配对码 */
export function ConnectScreen() {
  const language = usePhoneLanguage();
  const { en, t } = language;
  const link = useLinkState();
  const insets = useSafeAreaInsets();
  const [initial] = useState<Target | null>(() => connection.getState().target ?? loadTarget());
  const [host, setHost] = useState(initial ? formatHost(initial) : '');
  const [code, setCode] = useState(initial?.code ?? '');
  const [formError, setFormError] = useState<string | null>(null);
  const [scanning, setScanning] = useState(false);
  const connecting = link.status === 'connecting';
  const now = useNow(connecting && link.retryAt !== null);

  const closeScanner = useCallback(() => setScanning(false), []);
  const onScanned = useCallback((target: Target) => {
    setScanning(false);
    setHost(formatHost(target));
    setCode(target.code);
    setFormError(null);
    connection.connect(target);
  }, []);

  if (scanning) return <QrScanner onScanned={onScanned} onCancel={closeScanner} />;

  const submit = () => {
    const address = parseHostInput(host);
    if (!address) {
      setFormError('IP 格式不对，例如 192.168.1.23 或 192.168.1.23:8765');
      return;
    }
    const pairing = normalizeCode(code);
    if (!isValidCode(pairing)) {
      setFormError('配对码是 4 位字母或数字');
      return;
    }
    setFormError(null);
    connection.connect({ ...address, code: pairing });
  };

  return (
    <KeyboardAvoidingView behavior="padding" style={{ flex: 1, backgroundColor: colors.bg }}>
      <ScrollView
        keyboardShouldPersistTaps="handled"
        contentContainerStyle={{
          flexGrow: 1,
          flexDirection: 'row',
          gap: 40,
          paddingLeft: insets.left + 40,
          paddingRight: insets.right + 40,
          paddingTop: insets.top + 24,
          paddingBottom: insets.bottom + 24,
        }}
      >
        {/* 左栏：标题 */}
        <View style={{ flex: 1, justifyContent: 'center', gap: 8 }}>
          <View style={{ width: 40, height: 3, backgroundColor: colors.accent }} />
          <Text style={{ color: colors.text, fontFamily: mono, fontSize: 32, letterSpacing: 6 }}>SIGNAL LOST</Text>
          <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 13, letterSpacing: 2 }}>{t('终端配对')}</Text>
          <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 11, marginTop: 20 }}>
            {t('将手机和电脑连到同一网络。')}
          </Text>
          <View style={{ flexDirection: 'row', gap: 8, marginTop: 6 }}>
            <TextButton label="English" selected={en} primary={en} onPress={() => choosePairingLanguage(true)} />
            <TextButton label="中文" selected={!en} primary={!en} onPress={() => choosePairingLanguage(false)} />
          </View>
        </View>

        {/* 右栏：扫码和手动输入 */}
        <View style={{ flex: 1.3, justifyContent: 'center', gap: 12 }}>
          <TextButton primary label={t('扫描二维码')} onPress={() => setScanning(true)} />

          <View style={{ flexDirection: 'row', alignItems: 'center', gap: 10 }}>
            <View style={{ flex: 1, height: 1, backgroundColor: colors.border }} />
            <Text style={{ color: colors.dim, fontFamily: mono, fontSize: 12 }}>{t('或手动输入')}</Text>
            <View style={{ flex: 1, height: 1, backgroundColor: colors.border }} />
          </View>

          <View style={{ flexDirection: 'row', gap: 12 }}>
            <View style={{ flex: 2 }}>
              <Field
                label={t('IP 地址')}
                value={host}
                onChangeText={setHost}
                placeholder="192.168.1.23"
                keyboardType="url"
                autoCapitalize="none"
                returnKeyType="next"
              />
            </View>
            <View style={{ flex: 1 }}>
              <Field
                label={t('配对码')}
                value={code}
                onChangeText={(text) => setCode(text.toUpperCase())}
                placeholder="K7QX"
                autoCapitalize="characters"
                maxLength={4}
                returnKeyType="go"
                onSubmitEditing={submit}
              />
            </View>
          </View>
          {formError ? <Text selectable style={{ color: colors.amber, fontFamily: mono, fontSize: 13 }}>{t(formError)}</Text> : null}

          <TextButton label={t(connecting ? '重新连接' : '连接')} onPress={submit} />

          {connecting && link.target ? (
            <View style={{ gap: 8, borderWidth: 1, borderColor: colors.border, borderRadius: 2, padding: 12, backgroundColor: colors.panel }}>
              <Text selectable style={{ color: colors.text, fontFamily: mono, fontSize: 12 }}>
                {wsUrl(link.target)}
              </Text>
              <Text selectable style={{ color: colors.dim, fontFamily: mono, fontSize: 12 }}>
                {connectingText(link, now, language)}
              </Text>
              <TextButton label={t('取消')} onPress={() => connection.disconnect()} />
            </View>
          ) : null}

          {link.status === 'failed' && link.error ? (
            <Text selectable style={{ color: colors.red, fontFamily: mono, fontSize: 13 }}>
              {t(ERROR_TEXT[link.error.code] ?? '连接被拒绝')}
            </Text>
          ) : null}
        </View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}
