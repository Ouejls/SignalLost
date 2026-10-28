// 发送层：滑杆、旋钮这类拖动控件的 input。协议规定拖动中最多 10Hz；
// 节流掉的最新值在下一个时间点补发，所以停手后最后的值一定会发出去（相当于「松手时再发一次」）。
// 按钮、开关是一次性的操作，直接 connection.send，不经过这里。

import { connection } from './connection';
import type { InputValue } from './protocol';

const DRAG_HZ = 10;

interface Drag {
  lastSent: number;
  pending: InputValue | null;
  timer: ReturnType<typeof setTimeout> | null;
}

const drags = new Map<string, Drag>();

export function sendDragInput(w: string, v: InputValue): void {
  let drag = drags.get(w);
  if (!drag) {
    drag = { lastSent: 0, pending: null, timer: null };
    drags.set(w, drag);
  }
  const wait = drag.lastSent + 1000 / DRAG_HZ - Date.now();
  if (wait <= 0) {
    drag.lastSent = Date.now();
    drag.pending = null;
    connection.send('input', { w, v });
    return;
  }
  drag.pending = v;
  const current = drag;
  current.timer ??= setTimeout(() => {
    current.timer = null;
    if (current.pending === null) return;
    current.lastSent = Date.now();
    connection.send('input', { w, v: current.pending });
    current.pending = null;
  }, wait);
}
