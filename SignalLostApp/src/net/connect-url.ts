import { CONNECT_URL_PREFIX, DEFAULT_PORT, WS_PATH } from './protocol';

export interface Target {
  host: string;
  port: number;
  code: string;
}

const CODE_PATTERN = /^[A-Z0-9]{4}$/;

export function normalizeCode(code: string): string {
  return code.trim().toUpperCase();
}

export function isValidCode(code: string): boolean {
  return CODE_PATTERN.test(code);
}

function parsePort(text: string | undefined): number | null {
  if (text === undefined || text === '') return DEFAULT_PORT;
  const port = Number(text);
  return Number.isInteger(port) && port > 0 && port <= 65535 ? port : null;
}

/** 二维码内容：signallost://connect?host=192.168.1.23&port=8765&code=K7QX */
export function parseConnectUrl(text: string): Target | null {
  const trimmed = text.trim();
  if (!trimmed.toLowerCase().startsWith(CONNECT_URL_PREFIX)) return null;
  const query = trimmed.slice(CONNECT_URL_PREFIX.length).replace(/^\/?\?/, '');
  const params = new Map<string, string>();
  for (const pair of query.split('&')) {
    const [key, value = ''] = pair.split('=');
    try {
      params.set(decodeURIComponent(key), decodeURIComponent(value));
    } catch {
      return null;
    }
  }
  const host = params.get('host');
  const code = normalizeCode(params.get('code') ?? '');
  const port = parsePort(params.get('port'));
  if (!host || port === null || !isValidCode(code)) return null;
  return { host, port, code };
}

/** 手动输入的地址：「192.168.1.23」或「192.168.1.23:8765」 */
export function parseHostInput(text: string): { host: string; port: number } | null {
  const match = /^([A-Za-z0-9.-]+)(?::(\d+))?$/.exec(text.trim());
  if (!match) return null;
  const port = parsePort(match[2]);
  return port === null ? null : { host: match[1], port };
}

export function formatHost(target: { host: string; port: number }): string {
  return target.port === DEFAULT_PORT ? target.host : `${target.host}:${target.port}`;
}

export function wsUrl(target: Target): string {
  return `ws://${target.host}:${target.port}${WS_PATH}`;
}
