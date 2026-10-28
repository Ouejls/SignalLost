// 发送层：触摸。按下 / 抬起立即发；移动按 touchHz 节流，每根手指单独算，
// 节流掉的移动保留最新位置，到点补发，这样手指停下的位置不会丢。坐标由调用方换算成触摸区内的 0–1。

import { connection } from './connection';
import type { TouchPhase } from './protocol';

interface Finger {
  lastSent: number;
  pending: { x: number; y: number } | null;
  timer: ReturnType<typeof setTimeout> | null;
}

const fingers = new Map<number, Finger>();

/** 限制在 0–1，保留 4 位小数 */
function norm(v: number): number {
  return Math.round(Math.min(1, Math.max(0, v)) * 10000) / 10000;
}

function send(id: number, p: TouchPhase, x: number, y: number): void {
  connection.send('touch', { id, p, x: norm(x), y: norm(y) });
}

function release(id: number): void {
  const finger = fingers.get(id);
  if (finger?.timer) clearTimeout(finger.timer);
  fingers.delete(id);
}

export function touchDown(id: number, x: number, y: number): void {
  release(id);
  fingers.set(id, { lastSent: Date.now(), pending: null, timer: null });
  send(id, 0, x, y);
}

export function touchMove(id: number, x: number, y: number): void {
  const finger = fingers.get(id);
  const hz = connection.getState().touchHz;
  if (!finger || hz <= 0) return;
  const wait = finger.lastSent + 1000 / hz - Date.now();
  if (wait <= 0) {
    finger.lastSent = Date.now();
    finger.pending = null;
    send(id, 1, x, y);
    return;
  }
  finger.pending = { x, y };
  finger.timer ??= setTimeout(() => {
    finger.timer = null;
    if (!finger.pending) return;
    finger.lastSent = Date.now();
    send(id, 1, finger.pending.x, finger.pending.y);
    finger.pending = null;
  }, wait);
}

export function touchUp(id: number, x: number, y: number): void {
  if (!fingers.has(id)) return;
  release(id);
  send(id, 2, x, y);
}
