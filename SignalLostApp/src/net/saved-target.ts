// 记住上次成功连接的地址，重启 App 时先尝试自动重连
import 'expo-sqlite/localStorage/install';

import type { Target } from './connect-url';

const KEY = 'signallost.lastTarget';

export function loadTarget(): Target | null {
  try {
    const raw = globalThis.localStorage.getItem(KEY);
    if (!raw) return null;
    const value: unknown = JSON.parse(raw);
    const t = value as Partial<Target> | null;
    if (typeof t?.host === 'string' && typeof t.port === 'number' && typeof t.code === 'string') {
      return { host: t.host, port: t.port, code: t.code };
    }
  } catch (e) {
    console.warn('[NET] 读取上次的连接地址失败', e);
  }
  return null;
}

export function saveTarget(target: Target): void {
  try {
    globalThis.localStorage.setItem(KEY, JSON.stringify(target));
  } catch (e) {
    console.warn('[NET] 保存连接地址失败', e);
  }
}

export function clearTarget(): void {
  try {
    globalThis.localStorage.removeItem(KEY);
  } catch (e) {
    console.warn('[NET] 清除连接地址失败', e);
  }
}
