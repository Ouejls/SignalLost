// 发送层：按 motionHz 把 DeviceMotion 读数原样发给 PC（g 含重力的加速度 m/s²，r 姿态角弧度）。
// 只在在线且 motionHz > 0 时订阅传感器，节流在这里做，不分散到组件里。

import { DeviceMotion, type DeviceMotionMeasurement } from 'expo-sensors';

import { connection } from './connection';
import { warnOnce } from './net-log';

let subscription: { remove(): void } | null = null;
let activeHz = 0;
/** 下一条最早什么时候发 */
let nextDue = 0;

function onMeasurement(m: DeviceMotionMeasurement): void {
  const { accelerationIncludingGravity: g, rotation: r } = m;
  // 刚开始订阅时可能还没有姿态读数，或者读数是 NaN（JSON 里会变成 null）
  if (!g || !r || ![g.x, g.y, g.z, r.alpha, r.beta, r.gamma].every(Number.isFinite)) return;
  // 按时间表限频：每发一条就排下一个时间点，JS 短暂卡顿后晚到的读数会补上，平均接近 motionHz；
  // 落后超过两个间隔（刚订阅、长时间卡顿）就从现在重新排，不连发补齐
  const now = Date.now();
  if (now < nextDue) return;
  const interval = 1000 / activeHz;
  nextDue = now - nextDue > interval * 2 ? now + interval : nextDue + interval;
  connection.send('motion', { g: [g.x, g.y, g.z], r: [r.alpha, r.beta, r.gamma] });
}

/** 在线状态或 motionHz 变化时重新订阅 */
function update(): void {
  const { status, motionHz } = connection.getState();
  const hz = status === 'online' ? motionHz : 0;
  if (hz === activeHz) return;
  subscription?.remove();
  subscription = null;
  activeHz = hz;
  if (hz <= 0) {
    console.log('[NET] motion 停止发送');
    return;
  }
  // expo 要等离上次发事件「超过」这个间隔才发下一条，而传感器大约 20ms 才来一次数据，
  // 直接设成目标间隔会被拖到约 40ms 一条；所以设成一半，限频交给上面的时间表
  DeviceMotion.setUpdateInterval(Math.max(5, Math.floor(1000 / hz / 2)));
  nextDue = 0;
  subscription = DeviceMotion.addListener(onMeasurement);
  console.log(`[NET] motion 开始发送（${hz}Hz）`);
}

/** 开始按 motionHz 发 motion；返回取消订阅函数 */
export function startMotionSender(): () => void {
  DeviceMotion.isAvailableAsync().then(
    (available) => {
      if (!available) warnOnce('motion.unavailable', '这台设备没有 DeviceMotion，发不了 motion');
    },
    () => warnOnce('motion.unavailable', '查询 DeviceMotion 失败，可能发不了 motion'),
  );
  const offState = connection.subscribeState(update);
  update();
  return () => {
    offState();
    subscription?.remove();
    subscription = null;
    activeHz = 0;
  };
}
