import { useEffect, useState } from 'react';

/** 定时刷新的当前时间，用来显示倒计时；active 为 false 时不刷新 */
export function useNow(active: boolean, intervalMs = 200): number {
  const [now, setNow] = useState(Date.now);
  useEffect(() => {
    if (!active) return;
    setNow(Date.now());
    const id = setInterval(() => setNow(Date.now()), intervalMs);
    return () => clearInterval(id);
  }, [active, intervalMs]);
  return now;
}
