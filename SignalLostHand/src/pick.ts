import { handGeometry, type Landmark } from './geometry.ts';
import type { HandGeometry } from './protocol.ts';

/** right: send only the largest right hand (default). all: send every detected hand, the original behaviour. */
export type PickMode = 'right' | 'all';
/**
 * MediaPipe stops looking for new hands once numHands are tracked, so with 2 slots a bystander plus the
 * player's left hand can keep the right hand undetected. The right-hand mode tracks extra hands to rule them out.
 */
export const NUM_HANDS: Record<PickMode, number> = { right: 4, all: 2 };
export type Side = 'right' | 'left' | 'unknown';
/** One MediaPipe detection: 21 normalized landmarks and its top handedness label ("Left" / "Right"). */
export interface Detection { points: readonly Landmark[]; label: string }
export interface Candidate { points: readonly Landmark[]; geometry: HandGeometry; side: Side; span: number; picked: boolean }

/**
 * MediaPipe labels the subject's own hands on an unmirrored frame; a mirrored frame inverts the labels.
 * With the camera facing the player, mirror=true means the raw frame is unmirrored, and mirror=false
 * means the camera already mirrors it.
 */
export function playerSide(label: string, mirror: boolean): Side {
  if (label !== 'Left' && label !== 'Right') return 'unknown';
  return (label === 'Right') === mirror ? 'right' : 'left';
}

const PALM = [0, 5, 9, 13, 17];
/**
 * Hand size for picking, in image heights: the longest distance between the wrist and the finger roots.
 * Unlike size (wrist to middle root), it keeps the knuckle width when the palm tips toward the camera,
 * so a near hand that is foreshortened still beats a far upright one.
 */
export function palmSpan(points: readonly Landmark[], width: number, height: number): number {
  const aspect = width / height;
  let span = 0;
  for (let i = 0; i < PALM.length; i++)
    for (let j = i + 1; j < PALM.length; j++) {
      const a = points[PALM[i]], b = points[PALM[j]];
      span = Math.max(span, Math.hypot((a.x - b.x) * aspect, a.y - b.y));
    }
  return span;
}

/** Every valid detection, in input order; the hands to send are the ones with picked set. */
export function pickHands(detections: readonly Detection[], width: number, height: number, mirror: boolean, mode: PickMode): Candidate[] {
  const candidates: Candidate[] = [];
  for (const { points, label } of detections) {
    const geometry = handGeometry(points, width, height, mirror);
    if (geometry) candidates.push({ points, geometry, side: playerSide(label, mirror), span: palmSpan(points, width, height), picked: mode === 'all' });
  }
  if (mode === 'right') {
    let best: Candidate | undefined;
    for (const candidate of candidates)
      if (candidate.side === 'right' && (!best || candidate.span > best.span)) best = candidate;
    if (best) best.picked = true;
  }
  return candidates;
}
