import { useSyncExternalStore } from 'react';

const englishCopy: Record<string, string> = {
  '终端配对': 'Pair your phone',
  '将手机和电脑连到同一网络。': 'Connect the phone and PC to the same network.',
  '扫描二维码': 'Scan QR code',
  '或手动输入': 'or enter the details',
  'IP 地址': 'PC address',
  '配对码': 'Pairing code',
  '重新连接': 'Reconnect',
  '连接': 'Connect',
  '取消': 'Cancel',
  '正在连接…': 'Connecting…',
  '已连上，正在握手…': 'Connected. Pairing…',
  '连接失败': 'Connection failed',
  '连接关闭': 'Connection closed',
  '6 秒没有收到任何消息': 'No response for 6 seconds',
  'IP 格式不对，例如 192.168.1.23 或 192.168.1.23:8765': 'Enter the PC address shown in the lobby, e.g. 192.168.1.23.',
  '配对码是 4 位字母或数字': 'Enter the 4 letters or numbers shown on the PC.',
  '配对码不对，请重新扫码或核对配对码': 'Scan again or check the pairing code.',
  '协议版本不兼容，请更新 App 或游戏': 'Update the phone app and the PC game to matching versions.',
  '已被另一台终端顶替': 'Another phone connected.',
  '连接被拒绝': 'Connection refused',
  '正在检查相机权限…': 'Checking camera access…',
  '扫码需要使用相机': 'Allow camera access to scan the code.',
  '相机权限已被拒绝，请到系统设置里为 Signal Lost 打开相机权限': 'Enable camera access for Signal Lost in your phone settings.',
  '打开系统设置': 'Open settings',
  '允许使用相机': 'Allow camera',
  '返回手动输入': 'Enter details manually',
  '对准电脑屏幕上的二维码': 'Point the camera at the code on the PC screen.',
  '扫描游戏大厅的二维码': 'Scan the QR code in the game lobby.',
  '信号丢失': 'LINK LOST',
  '正在重新连接…': 'Reconnecting…',
  '重新配对': 'Pair again',
  '等待 PC 下发界面…': 'Waiting for the PC…',
  '全屏触摸区（暂未实现）': 'Touch surface unavailable',
  '暂未实现': 'Control unavailable',
};

let english = true;
let pairingPreference: boolean | null = null;
const listeners = new Set<() => void>();
const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
};
const snapshot = () => english;
const original = (source: string) => source;
const englishText = (source: string) => englishCopy[source] ?? source;

export function selectPhoneLanguage(useEnglish: boolean) {
  if (english === useEnglish) return;
  english = useEnglish;
  listeners.forEach((notify) => notify());
}

export function choosePairingLanguage(useEnglish: boolean) {
  pairingPreference = useEnglish;
  selectPhoneLanguage(useEnglish);
}

export function pairingLanguage(): 'en' | 'zh' | undefined {
  if (pairingPreference === null) return undefined;
  return pairingPreference ? 'en' : 'zh';
}

/** A choice on the pairing page applies once, when the PC first sends its lobby. */
export function acceptScreenLanguage(inLobby: boolean, hostEnglish: boolean | null): string | null {
  const preferred = pairingPreference;
  pairingPreference = null;
  if (hostEnglish === null) return null;
  if (inLobby && preferred !== null && preferred !== hostEnglish) return preferred ? 'language-en' : 'language-zh';
  selectPhoneLanguage(hostEnglish);
  return null;
}

export function usePhoneLanguage() {
  const en = useSyncExternalStore(subscribe, snapshot, snapshot);
  return { en, t: en ? englishText : original };
}

export function connectionReason(reason: string, t: (source: string) => string) {
  if (reason.startsWith('连接关闭（') && reason.endsWith('）')) {
    return t('连接关闭') + ' (' + reason.slice(5, -1) + ')';
  }
  return t(reason);
}
