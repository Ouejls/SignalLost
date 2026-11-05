import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { fileURLToPath } from 'node:url';
import fs from 'node:fs';
import path from 'node:path';
import assert from 'node:assert/strict';

const execute = promisify(execFile);
const here = path.dirname(fileURLToPath(import.meta.url));
const project = path.resolve(here, '../../SignalLostUnity');
const artifacts = path.resolve(here, '../test-results');
const cli = process.env.UNITY_CLI_BINARY || (process.platform === 'win32' ? 'D:/Unity/CLI/bin/unity.exe' : 'unity');
fs.mkdirSync(artifacts, { recursive: true });
const checks = [];
const pause = ms => new Promise(resolve => setTimeout(resolve, ms));
async function command(args) {
  const fence = args.indexOf('--');
  const before = fence < 0 ? args : args.slice(0, fence);
  const after = fence < 0 ? [] : args.slice(fence);
  const { stdout } = await execute(cli, ['command', ...before, '--project-path', project, '--caller', 'plugin', '--skill', 'unity-cli', '--format', 'json', '--timeout', '120', ...after], { windowsHide: true, maxBuffer: 4 * 1024 * 1024 });
  const envelope = JSON.parse(stdout);
  if (!envelope.success) throw new Error(JSON.stringify(envelope.errors));
  return envelope.data.result;
}
async function evaluate(code) {
  const result = await command(['script', 'eval', '--', '--code', code, '--timeout', '90']);
  if (!result.success) throw new Error(JSON.stringify(result));
  return result.result;
}
const levelType = 'SignalLost.Prototypes.Level1Maintenance.MaintenanceLevel';
async function state() {
  return JSON.parse(await evaluate('return Newtonsoft.Json.JsonConvert.SerializeObject(UnityEngine.Object.FindFirstObjectByType<' + levelType + '>().VerificationState());'));
}
async function until(predicate, description, timeout = 12000) {
  const end = Date.now() + timeout;
  let value;
  do { value = await state(); if (predicate(value)) return value; await pause(120); } while (Date.now() < end);
  throw new Error(description + ': ' + JSON.stringify(value));
}
function pass(description) { checks.push(description); console.log('[PASS] ' + description); }
class Peer {
  sequence = 0;
  messages = [];
  socket;
  async open(route, hello) {
    this.socket = new WebSocket('ws://127.0.0.1:8765/' + route);
    this.socket.addEventListener('message', event => this.messages.push(JSON.parse(event.data)));
    this.socket.addEventListener('error', () => {});
    await new Promise((resolve, reject) => {
      this.socket.addEventListener('open', resolve, { once: true });
      this.socket.addEventListener('error', () => reject(new Error('Could not connect to ' + route)), { once: true });
    });
    this.send('hello', hello);
    return this;
  }
  send(t, d) { if (this.socket.readyState === WebSocket.OPEN) this.socket.send(JSON.stringify({ t, s: ++this.sequence, d })); }
  close() { if (this.socket.readyState < WebSocket.CLOSING) this.socket.close(1000, 'verification'); }
}
const peers = [];
const handHello = { proto: 1, client: 'hand', camera: { w: 1280, h: 720, fps: 30 } };
const hand = { x: .5, y: .5, size: .2, pinch: 0, grip: 0, roll: 0 };
let lost = false, spectator = true, phoneAlpha = 0, phoneTilt = 0, handPeer, phonePeer;
let pump, heartbeat;
async function waitForEditor() {
  const deadline = Date.now() + 120000;
  while (true) {
    try {
      await execute(cli, ['status','--until-ready','--timeout','90','--project-path',project,'--format','json'], { windowsHide:true, maxBuffer:2*1024*1024 });
      return;
    } catch(error) {
      let response;
      try { response=JSON.parse(error.stdout); } catch { throw error; }
      const transient=(response.errors??[]).some(e=>['STATUS_NO_INSTANCES','STATUS_PIPELINE_LOAD_PENDING'].includes(e.code))
        || JSON.stringify(response.data).includes('Running managed callbacks');
      if(!transient || Date.now()>deadline)throw error;
      await pause(1000);
    }
  }
}
function aim(target) { hand.x = .5 + (target[0] - .5) * .5625; hand.y = .5 + (target[1] - .5) * .8; }
function grip(value) { hand.pinch = hand.grip = value ? 1 : 0; }
function roll(degrees) { const r = degrees * Math.PI / 180; hand.roll = Math.atan2(Math.sin(r), Math.cos(r)); }
async function turn(from, to, ms = 600) {
  const steps = Math.max(12, Math.ceil(ms / 30));
  for (let i = 1; i <= steps; i++) { roll(from + (to - from) * i / steps); await pause(ms / steps); }
}
async function capture(name) {
  const result = await command(['capture', 'screenshot', '--', '--view', 'game', '--output', path.join(artifacts, name), '--width', '1600', '--height', '900']);
  assert.equal(result.success, true);
}

try {
  await waitForEditor();
  const initial = await state();
  assert.equal(initial.input, 'Hand', 'Start the first level with its default hand input');
  await evaluate('var l=UnityEngine.Object.FindFirstObjectByType<' + levelType + '>(); l.autoAdvance=false; l.ResetLevel(); return true;');
  phonePeer = await new Peer().open('terminal', { proto: 1, code: initial.cameraCode, device: { model: 'L1 contract test', os: 'node', amplitude: true }, screen: { w: 1920, h: 1080 } });
  peers.push(phonePeer);
  const firstHand = await new Peer().open('hand', handHello); peers.push(firstHand);
  await pause(300);
  const bad = await new Peer().open('hand', { ...handHello, proto: 99 }); peers.push(bad);
  bad.send('hello', handHello); // A rejected session must never become active on a second hello.
  await pause(350);
  assert.ok(bad.messages.some(m => m.t === 'error' && m.d.code === 'badProto'));
  assert.ok(!bad.messages.some(m => m.t === 'welcome'));
  pass('bad protocol is rejected permanently for that connection');
  handPeer = await new Peer().open('hand', handHello); peers.push(handPeer);
  await pause(350);
  assert.ok(firstHand.messages.some(m => m.t === 'error' && m.d.code === 'replaced'));
  assert.ok(phonePeer.socket.readyState === WebSocket.OPEN);
  pass('hand replacement leaves the phone connection intact');

  pump = setInterval(() => {
    let hands = lost ? [] : [{ ...hand }];
    if (!lost && spectator) hands.push({ x: .98, y: .04, size: .06, pinch: 1, grip: 1, roll: 1.5 });
    if (Math.floor(Date.now() / 500) % 2) hands.reverse();
    handPeer.send('hand', { hands });
    phonePeer.send('motion', { g: [0, Math.sin(phoneTilt) * 9.81, -Math.cos(phoneTilt) * 9.81], r: [phoneAlpha, 0, 0] });
  }, 33);
  heartbeat = setInterval(() => { phonePeer.send('ping', { t: Date.now() }); handPeer.send('ping', { t: Date.now() }); }, 2000);
  await until(s => s.stage === 'Unbolt' && s.calibrated, 'calibration');
  pass('stable hand calibrates with an out-of-frame spectator and shuffled hand order');
  await evaluate('UnityEngine.Object.FindFirstObjectByType<' + levelType + '>().Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.PhoneTouch); return true;');
  phonePeer.send('touch', { id: 0, p: 0, x: .02, y: .98 });
  await pause(400);
  let phoneState = await state();
  assert.equal(phoneState.input, 'PhoneTouch');
  assert.equal(phoneState.grabbing, true);
  assert.ok(Math.abs(phoneState.handPosition[0]-.02)<.02 && Math.abs(phoneState.handPosition[1]-.98)<.02);
  assert.ok(phonePeer.messages.some(m=>m.t==='screen'&&m.d.widgets.some(w=>w.type==='pad')));
  pass('phone touch fallback publishes its pad and maps touch position and grabbing');
  phoneAlpha=.4;await pause(350);
  phoneState=await state();assert.ok(Math.abs(phoneState.handRoll)>15);
  pass('phone orientation supplies wrist twist through the existing motion protocol');
  phonePeer.send('lifecycle',{state:'background'});
  await until(s=>s.paused,'phone background pause');
  phonePeer.send('lifecycle',{state:'active'});
  await until(s=>!s.paused&&s.input==='PhoneTouch','phone foreground resume');
  pass('phone background pauses and resumes without switching input sources');
  phonePeer.send('touch',{id:0,p:2,x:.02,y:.98});
  phoneAlpha=0;
  await evaluate('var l=UnityEngine.Object.FindFirstObjectByType<' + levelType + '>(); l.Input.SelectSource(SignalLost.Core.Arm.ArmInputRouter.InputSource.Hand); l.ResetLevel(); return true;');
  await until(s=>s.stage==='Unbolt'&&s.calibrated,'hand mode after fallback test');
  await capture('level1-01-closed.png');
  for (let index = 0; index < 3; index++) {
    const before = await state();
    aim(before.bolts[index].target); grip(false); roll(0); await pause(400);
    grip(true); await pause(250);
    await turn(0, -100); await pause(150);
    if (index === 0) {
      const forward = (await state()).bolts[0].angle;
      await turn(-100, -60, 300); await pause(120);
      const reverse = (await state()).bolts[0].angle;
      assert.ok(Math.abs(reverse - forward) < 1, 'reverse rotation must not reduce or increase progress');
      pass('reverse wrist rotation preserves bolt progress');
    }
    grip(false); await pause(250); roll(0); await pause(200);
    grip(true); await pause(220); await turn(0, -100);
    grip(false); await pause(250); roll(0); await pause(200);
    grip(true); await pause(220); await turn(0, -100);
    await until(s => s.bolts[index].removed, 'bolt ' + index);
    grip(false); await pause(220);
  }
  let s = await until(s => s.stage === 'Diagnose', 'panel opening');
  assert.ok(s.bolts.every(b => Math.abs(b.angle - 270) < .1));
  assert.deepEqual(s.parts.slice(0,3).map(p=>[p.inputVoltage,p.outputVoltage]),[[24,24],[24,0],[0,0]]);
  pass('three bolts ratchet to exactly 270 degrees and unlock the hinged panel');
  await capture('level1-02-diagnostics.png');

  aim(s.parts[0].target); roll(0); await pause(350); grip(true); await pause(250);
  aim([.16, .83]); await pause(600);
  s = await state();
  assert.equal(s.parts[0].installed, false);
  assert.equal(s.stage, 'Diagnose');
  assert.ok(phonePeer.messages.some(m => m.t === 'vibrate' && m.d.preset === 'warn'));
  pass('wrong module removal produces warning feedback without resetting the level');
  aim(s.slots[0]); await pause(900);
  await until(s => s.parts[0].installed && !s.held && s.parts[0].slotDistance < .01 && s.parts[0].slotAngle < .5, 'wrong module reinsertion');
  grip(false); await pause(250);
  pass('normal module can be returned to its original socket');

  s = await state(); aim(s.parts[1].target); await pause(350); grip(true); await pause(250);
  aim([.46, .86]); await pause(450); grip(false); await pause(700);
  s = await until(s => s.stage === 'Replace', 'faulty module B removed');
  pass('faulty B is diagnosed and can be put down on the workbench');

  aim(s.parts[3].target); roll(0); await pause(400); grip(true); await pause(300);
  lost = true; await pause(700); s = await state();
  // The CLI read itself takes time, so confirm the eventual release separately, not a sub-second wall-clock assertion.
  await pause(450);
  s = await until(s => !s.held && !s.grabbing, 'lost hand release');
  assert.equal(s.calibrated, true);
  pass('lost tracking releases the held spare and preserves calibration');
  lost = false; grip(false); await pause(600);
  s = await state(); aim(s.parts[3].target); await pause(500); grip(true); await pause(300);
  s = await state();
  assert.equal(s.held, '备件 B');
  const misalignedWrist = s.parts[3].roll - 60;
  await turn(0, misalignedWrist, 400);
  aim(s.slots[1]); await pause(850);
  s = await state();
  assert.equal(s.parts[3].installed, false);
  pass('misaligned replacement is rejected outside the 10 degree tolerance');
  const correction = s.parts[3].roll;
  await turn(misalignedWrist, misalignedWrist + correction, 750);
  s = await until(s => s.repaired, 'replacement alignment and capture');
  grip(false);
  await until(s => s.stage === 'Complete', 'power restoration');
  s = await state();
  assert.ok([s.parts[0],s.parts[2],s.parts[3]].every(p=>p.slotDistance<.01&&p.slotAngle<.5));
  pass('aligned replacement locks, all three modules regain power, and the level completes');
  await capture('level1-03-restored.png');

  await evaluate('UnityEngine.Object.FindFirstObjectByType<' + levelType + '>().autoAdvance=true; return true;');
  await pause(1800);
  const flow = JSON.parse(await evaluate('return Newtonsoft.Json.JsonConvert.SerializeObject(new { scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, online=SignalLost.Prototypes.PhoneTerminal.Terminal.IsOnline, code=SignalLost.Prototypes.PhoneTerminal.Terminal.Instance.Code });'));
  assert.ok(flow.scene.includes('Level2Shaft'));
  assert.equal(flow.online, true);
  assert.equal(flow.code, initial.cameraCode);
  assert.equal(phonePeer.messages.filter(m => m.t === 'welcome').length, 1);
  assert.ok(phonePeer.messages.some(m => m.t === 'screen' && m.d.id === 'shaft'));
  pass('transition to level 2 preserves the phone socket, pairing code and replaces its dashboard');
  const consoleState = await command(['console', 'get', '--', '--level', 'error', '--tail', '20']);
  assert.equal(consoleState.entries.length, 0, JSON.stringify(consoleState.entries));
  pass('no Unity runtime errors during the full input-driven walkthrough');
  fs.writeFileSync(path.join(artifacts, 'unity-level1.json'), JSON.stringify({ passed: true, checks, phoneMessages: phonePeer.messages.reduce((all,m)=>(all[m.t]=(all[m.t]??0)+1,all),{}) }, null, 2));
} catch(error) {
  fs.writeFileSync(path.join(artifacts,'unity-level1.json'),JSON.stringify({passed:false,checks,error:String(error)},null,2));
  console.error(error);
  process.exitCode=1;
} finally {
  clearInterval(pump);clearInterval(heartbeat);
  for(const peer of peers)peer.close();
  await pause(300);
}
