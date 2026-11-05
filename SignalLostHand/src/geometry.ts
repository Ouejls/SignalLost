import type { HandGeometry } from './protocol.ts';
export interface Landmark { x: number; y: number; z?: number }
const clamp = (v: number) => Math.min(1, Math.max(0, v));

/** All distances are measured in units of image height; aspect correction is essential. */
export function handGeometry(points: readonly Landmark[], width: number, height: number, mirror: boolean): HandGeometry | null {
  if (points.length !== 21 || width <= 0 || height <= 0 || points.some(p => !Number.isFinite(p.x) || !Number.isFinite(p.y))) return null;
  const aspect = width / height;
  const distance = (a: number, b: number) => Math.hypot((points[a].x - points[b].x) * aspect, points[a].y - points[b].y);
  const size = distance(0, 9);
  if (size < 0.00001) return null;
  const roots = [0, 5, 9, 13, 17];
  const x = roots.reduce((v, i) => v + points[i].x, 0) / roots.length;
  const y = roots.reduce((v, i) => v + points[i].y, 0) / roots.length;
  const tipDistance = [8, 12, 16, 20].reduce((v, i) => v + distance(0, i), 0) / 4 / size;
  const dx = (points[9].x - points[0].x) * aspect * (mirror ? -1 : 1);
  const dy = points[9].y - points[0].y;
  let roll = Math.atan2(dx, -dy);
  if (roll <= -Math.PI) roll = Math.PI;
  return {
    x: clamp(mirror ? 1 - x : x), y: clamp(y), size: clamp(size),
    pinch: clamp(1 - (distance(4, 8) / size - 0.12) / 0.75),
    grip: clamp((1.9 - tipDistance) / 0.95), roll,
  };
}
