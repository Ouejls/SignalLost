// 触摸板按住期间锁住仪表盘的滚动：Android 上 ScrollView 会抢走竖向拖动，触摸板就收到取消

let locks = 0;
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of listeners) listener();
}

/** 返回解锁函数，重复调用无害 */
export function lockScroll(): () => void {
  locks += 1;
  emit();
  let released = false;
  return () => {
    if (released) return;
    released = true;
    locks -= 1;
    emit();
  };
}

export function isScrollLocked(): boolean {
  return locks > 0;
}

export function subscribeScrollLock(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}
