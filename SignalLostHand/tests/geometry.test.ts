import { test } from 'node:test';
import assert from 'node:assert/strict';
import { handGeometry, type Landmark } from '../src/geometry.ts';
import { parsePacket } from '../src/protocol.ts';
function openHand(): Landmark[]{
  const p=Array.from({length:21},()=>({x:.5,y:.5}));
  p[0]={x:.5,y:.7};p[5]={x:.4,y:.52};p[9]={x:.5,y:.5};p[13]={x:.6,y:.52};p[17]={x:.68,y:.56};
  p[4]={x:.20,y:.52};p[8]={x:.35,y:.2};p[12]={x:.5,y:.1};p[16]={x:.63,y:.2};p[20]={x:.73,y:.3};
  return p;
}
test('palm center uses exactly wrist and four MCPs; mirrors only x',()=>{
  const p=openHand();const h=handGeometry(p,1280,720,false)!;const mirrored=handGeometry(p,1280,720,true)!;
  assert.ok(Math.abs(h.x-(.5+.4+.5+.6+.68)/5)<1e-9);
  assert.ok(Math.abs(h.y-(.7+.52+.5+.52+.56)/5)<1e-9);
  assert.ok(Math.abs(mirrored.x-(1-h.x))<1e-9);assert.equal(mirrored.y,h.y);
});
test('open hand stays below release threshold; closed fist and pinch exceed grab threshold',()=>{
  const p=openHand();assert.ok(handGeometry(p,1280,720,false)!.grip<.5);
  for(const i of [4,8,12,16,20])p[i]={x:.5,y:.59};
  const h=handGeometry(p,1280,720,false)!;assert.ok(h.grip>.7);assert.ok(h.pinch>.7);
});
test('pinch and grip are invariant to hand distance / uniform scale',()=>{
  const p=openHand();const scaled=p.map(v=>({x:.5+(v.x-.5)*.5,y:.5+(v.y-.5)*.5}));
  const a=handGeometry(p,1280,720,true)!;const b=handGeometry(scaled,1280,720,true)!;
  assert.ok(Math.abs(a.grip-b.grip)<1e-9);assert.ok(Math.abs(a.pinch-b.pinch)<1e-9);
  assert.ok(Math.abs(a.size/2-b.size)<1e-9);
});
test('pixel aspect and mirrored clockwise roll follow protocol',()=>{
  const p=openHand();p[9]={x:.4,y:.6};
  const a=handGeometry(p,1280,720,true)!;assert.ok(a.roll>0);
  assert.ok(Math.abs(a.size-Math.hypot(.1*1280/720,.1))<1e-9);
  assert.ok(Math.abs(a.roll-Math.atan2(.1*1280/720,.1))<1e-9);
});
test('degenerate and nonfinite landmarks are rejected',()=>{
  assert.equal(handGeometry([],1280,720,true),null);
  assert.equal(handGeometry(Array.from({length:21},()=>({x:.5,y:.5})),1280,720,true),null);
  const p=openHand();p[4].x=NaN;assert.equal(handGeometry(p,1280,720,true),null);
});
test('wire envelopes reject malformed or non-monotonic-shape sequences',()=>{
  assert.equal(parsePacket('x'),null);assert.equal(parsePacket('{"t":"welcome","s":0,"d":{}}'),null);
  assert.equal(parsePacket('{"t":"welcome","s":1,"d":[]}'),null);
  assert.equal(parsePacket('{"t":"welcome","s":1,"d":{"proto":1}}')?.t,'welcome');
});
