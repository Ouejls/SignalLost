import { test } from 'node:test';
import assert from 'node:assert/strict';
import { handGeometry, type Landmark } from '../src/geometry.ts';
import { NUM_HANDS, palmSpan, pickHands, playerSide, type Detection } from '../src/pick.ts';

const W = 1280, H = 720, ASPECT = W / H;
// Palm and fingertips of an upright hand in units of palm length (wrist to middle root = 1); y grows downward.
const SHAPE: Record<number, [number, number]> = {
  0: [0, 0], 5: [-.32, -.95], 9: [0, -1], 13: [.24, -.93], 17: [.45, -.82],
  4: [-.85, -.55], 8: [-.4, -1.75], 12: [0, -1.85], 16: [.3, -1.75], 20: [.55, -1.45],
};
/** Wrist at (x, y); palm in image heights; tilt < 1 foreshortens the finger direction (palm tipping toward the camera); turn rotates in the image plane. */
function hand(x: number, y: number, palm: number, { tilt = 1, turn = 0 } = {}): Landmark[] {
  return Array.from({ length: 21 }, (_, i) => {
    const [u, v] = SHAPE[i] ?? SHAPE[0];
    const tv = v * tilt;
    const ru = u * Math.cos(turn) - tv * Math.sin(turn), rv = u * Math.sin(turn) + tv * Math.cos(turn);
    return { x: x + ru * palm / ASPECT, y: y + rv * palm };
  });
}
const sent = (detections: Detection[], mirror = true) => pickHands(detections, W, H, mirror, 'right').filter(c => c.picked);

test('right mode sends only the largest right hand, whatever the detection order', () => {
  const player = { points: hand(.45, .7, .16), label: 'Right' };
  const leftHand = { points: hand(.7, .72, .2), label: 'Left' };
  const bystander = { points: hand(.15, .35, .07), label: 'Right' };
  for (const order of [[player, leftHand, bystander], [bystander, leftHand, player], [leftHand, bystander, player]]) {
    const picked = sent(order);
    assert.equal(picked.length, 1);
    assert.deepEqual(picked[0].geometry, handGeometry(player.points, W, H, true));
  }
});

test('handedness follows the mirror setting: a self-mirroring camera swaps the labels', () => {
  assert.equal(playerSide('Right', true), 'right');
  assert.equal(playerSide('Left', true), 'left');
  assert.equal(playerSide('Left', false), 'right');
  assert.equal(playerSide('Right', false), 'left');
  assert.equal(playerSide('', true), 'unknown');
  const labelledLeft = { points: hand(.5, .7, .14), label: 'Left' };
  const labelledRight = { points: hand(.3, .7, .2), label: 'Right' };
  const picked = sent([labelledRight, labelledLeft], false);
  assert.equal(picked.length, 1);
  assert.equal(picked[0].points, labelledLeft.points);
});

test('a near palm tipped toward the camera still beats a far upright right hand', () => {
  const near = hand(.45, .75, .18, { tilt: .35 });
  const far = hand(.75, .55, .09);
  // The protocol size alone would prefer the far hand.
  assert.ok(handGeometry(near, W, H, true)!.size < handGeometry(far, W, H, true)!.size);
  assert.ok(palmSpan(near, W, H) > palmSpan(far, W, H));
  const picked = sent([{ points: far, label: 'Right' }, { points: near, label: 'Right' }]);
  assert.equal(picked[0].points, near);
});

test('palm span is measured in image heights and does not change as the wrist turns', () => {
  const upright = palmSpan(hand(.5, .7, .2), W, H);
  for (const turn of [Math.PI / 2, -Math.PI / 3, Math.PI])
    assert.ok(Math.abs(palmSpan(hand(.5, .5, .2, { turn }), W, H) - upright) < 1e-9);
  assert.ok(Math.abs(upright - .2 * Math.hypot(.32, .95)) < 1e-9);
});

test('no right hand in view sends nothing, but every hand stays available for the overlay', () => {
  const candidates = pickHands([{ points: hand(.4, .7, .2), label: 'Left' }, { points: hand(.6, .7, .2), label: '' }], W, H, true, 'right');
  assert.deepEqual(candidates.map(c => [c.side, c.picked]), [['left', false], ['unknown', false]]);
});

test('all mode keeps the original output: every valid hand, in order, with two MediaPipe slots', () => {
  const detections = [{ points: hand(.4, .7, .2), label: 'Left' }, { points: [], label: 'Right' }, { points: hand(.6, .7, .1), label: '' }];
  const candidates = pickHands(detections, W, H, true, 'all');
  assert.deepEqual(candidates.map(c => c.geometry), [handGeometry(detections[0].points, W, H, true), handGeometry(detections[2].points, W, H, true)]);
  assert.ok(candidates.every(c => c.picked));
  assert.equal(NUM_HANDS.all, 2);
  assert.ok(NUM_HANDS.right > NUM_HANDS.all);
});
