// 关卡 4 自动联调：同时扮演手机（/terminal，发 motion）和手势端（/hand，发 hand），像玩家一样走完整关并检查 PC 的回应。
//
// 用法（Unity 打开 Level4Eva 场景并进入 Play；不要同时开着真的手势控制台和手机，它们会把模拟连接顶掉）：
//   node level4-autopilot.mjs [--project <SignalLostUnity 路径>] [--shots <截图目录>] [--host 127.0.0.1] [--port 8765]
// 需要 Node 23.6+（自带 WebSocket）和 Unity CLI（unity，用 script eval 读配对码、打开状态文件、重置关卡）。
// 关卡状态从 Unity 每 0.1 秒写的 JSON 文件读（EvaLevel.StateFile，默认关闭，脚本开始时打开、结束时关掉）。
// 全部通过时退出码为 0。检查项：对位的方向映射（平移和翻滚一起用、不吸附）、对位后的自由飞行（平移速度、翻滚角速度上限、
// 回中立停住、不自动回正）、手能指到的结构都能抓、轻结构直接跟手（旋钮是棘轮：往回转只打滑）、手抖 / 跟踪丢失 / 识别跳变 / 拧旋钮时手心甩出去都不推机器人（快速拧、快速拉不算跳变；跟踪丢失后轻结构照样跟手走）、拧过头时到位那一帧不推机器人、机械手平移和扭转都不锁（结构跟不上的部分把机器人反推开）、
// 抓着结构时推进器照样飞（结构被身子带着沿导轨 / 绕转轴走）、翻滚绕机械爪转、机械臂伸到头就拽住机器人（不脱手）、
// 弹性挡板的弯导轨（推进方向要跟着转、要顶过回弹力）和保持、锁定环转一整圈（转完机器人回到正立）、天线卡口跟着翻滚转、
// 后台暂停、重连重发界面，以及每个事件的手机震动。
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFile } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const argv = process.argv.slice(2);
const opt = {};
for (let i = 0; i < argv.length; i++)
  if (argv[i].startsWith('--')) opt[argv[i].slice(2)] = argv[i + 1] === undefined || argv[i + 1].startsWith('--') ? true : argv[++i];
const HOST = opt.host ?? '127.0.0.1';
const PORT = Number(opt.port ?? 8765);
const PROJECT = path.resolve(opt.project ?? path.join(path.dirname(fileURLToPath(import.meta.url)), '../../../..'));
const SHOTS = typeof opt.shots === 'string' ? path.resolve(opt.shots) : null;
const STATE = path.join(os.tmpdir(), `signallost-level4-state-${process.pid}.json`);
let CODE = '';

function unity(args, timeout = 150000) {
  return new Promise((resolve, reject) =>
    execFile('unity', [...args, '--project-path', PROJECT, '--format', 'json'], { windowsHide: true, timeout, maxBuffer: 8 << 20 }, (err, stdout) => {
      try {
        const e = JSON.parse(stdout);
        if (!e.success) return reject(new Error(JSON.stringify(e.errors)));
        resolve(e.data);
      } catch {
        reject(err ?? new Error(stdout));
      }
    }),
  );
}
async function evaluate(code) {
  const data = await unity(['command', 'script', 'eval', '--caller', 'plugin', '--skill', 'unity-cli', '--timeout', '120', '--code', code]);
  const r = data.result;
  if (!r.success) throw new Error(JSON.stringify(r.diagnostics ?? r));
  return r.result;
}
const LEVEL = 'UnityEngine.Object.FindFirstObjectByType<SignalLost.Prototypes.Level4Eva.EvaLevel>()';
/** 截一张 Game 视图（不阻塞：截图期间照常发 motion 和 hand） */
async function shot(name) {
  if (!SHOTS) return;
  try {
    await unity(['command', 'capture', 'game_view', '--save_path', `Shots/${name}.png`, '--caller', 'plugin', '--skill', 'unity-cli']);
    fs.mkdirSync(SHOTS, { recursive: true });
    fs.copyFileSync(path.join(PROJECT, 'Assets', 'Shots', `${name}.png`), path.join(SHOTS, `${name}.png`));
    log('📸', path.join(SHOTS, `${name}.png`));
  } catch (e) {
    log('📸 截图失败', e.message);
  }
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const t0 = Date.now();
const stamp = () => ((Date.now() - t0) / 1000).toFixed(1).padStart(6);
const log = (...a) => console.log(`[${stamp()}]`, ...a);
const checks = [];
let failed = 0;
function check(ok, what, detail = '') {
  checks.push({ ok, what });
  if (!ok) failed++;
  console.log(`${ok ? '  ✔' : '  ✘'} ${what}${detail ? ` — ${detail}` : ''}`);
  return ok;
}

// ---------------------------------------------------------------------------
// 手机姿态 → motion（g 含重力、r = W3C α β γ）
// 中立：横屏平放、屏幕朝上、顶端朝左；设备 +x 指向玩家前方，+y 指向玩家左边
// ---------------------------------------------------------------------------
const G = 9.81;
const D = Math.PI / 180;
const mul = (a, b) => a.map((row, i) => b[0].map((_, j) => row.reduce((s, _, k) => s + a[i][k] * b[k][j], 0)));
const rotX = (t) => [[1, 0, 0], [0, Math.cos(t), -Math.sin(t)], [0, Math.sin(t), Math.cos(t)]];
const rotY = (t) => [[Math.cos(t), 0, Math.sin(t)], [0, 1, 0], [-Math.sin(t), 0, Math.cos(t)]];
const rotZ = (t) => [[Math.cos(t), -Math.sin(t), 0], [Math.sin(t), Math.cos(t), 0], [0, 0, 1]];
const HEADING = 0.7; // 玩家面朝的方向和正北的夹角，随便取一个，确认 PC 不依赖它
const R0 = rotZ(Math.PI / 2 + HEADING);
/** pose：right 右倾、forward 前倾、spin 顺时针转（都是度） */
function motionFor(pose) {
  // 先绕屏幕法线转，再在世界里前后、左右倾斜（玩家的前方 = 设备 +x，右方 = 设备 -y）
  const spun = mul(rotZ(-pose.spin * D), R0);
  // 世界里玩家的前、右轴：中立时设备 +x、-y 在世界里的方向
  const F = [R0[0][0], R0[1][0], R0[2][0]];
  const Rt = [-R0[0][1], -R0[1][1], -R0[2][1]];
  const R = mul(axisAngle(Rt, -pose.forward * D), mul(axisAngle(F, pose.right * D), spun));
  const n = () => (Math.random() - 0.5) * 0.04;
  const g = [R[2][0] * -G + n(), R[2][1] * -G + n(), R[2][2] * -G + n()];
  const beta = Math.asin(Math.max(-1, Math.min(1, R[2][1])));
  const gamma = Math.atan2(-R[2][0], R[2][2]);
  let alpha = Math.atan2(-R[0][1], R[1][1]);
  if (alpha < 0) alpha += 2 * Math.PI; // expo 的 α 在 0..2π
  return { g, r: [alpha, beta, gamma] };
}
function axisAngle(a, t) {
  const [x, y, z] = a;
  const c = Math.cos(t), s = Math.sin(t), C = 1 - c;
  return [
    [c + x * x * C, x * y * C - z * s, x * z * C + y * s],
    [y * x * C + z * s, c + y * y * C, y * z * C - x * s],
    [z * x * C - y * s, z * y * C + x * s, c + z * z * C],
  ];
}

// ---------------------------------------------------------------------------
// 连接
// ---------------------------------------------------------------------------
class Peer {
  constructor(name, path, hello) {
    this.name = name;
    this.path = path;
    this.hello = hello;
    this.seq = 0;
    this.inbox = [];
    this.handlers = [];
  }
  async open() {
    this.seq = 0;
    this.ws = new WebSocket(`ws://${HOST}:${PORT}${this.path}`);
    this.ws.addEventListener('message', (e) => {
      const m = JSON.parse(e.data);
      this.inbox.push(m);
      if (m.t !== 'pong') this.handlers.forEach((h) => h(m));
    });
    await new Promise((res, rej) => {
      this.ws.addEventListener('open', res, { once: true });
      this.ws.addEventListener('error', () => rej(new Error(`${this.name} 连不上 ${this.path}`)), { once: true });
    });
    this.send('hello', this.hello);
    this.ping = setInterval(() => this.send('ping', { t: Date.now() }), 2000);
  }
  send(t, d) {
    if (this.ws?.readyState === WebSocket.OPEN) this.ws.send(JSON.stringify({ t, s: ++this.seq, d }));
  }
  close() {
    clearInterval(this.ping);
    this.ws?.close(1000, 'autopilot');
  }
}

const phone = new Peer('手机', '/terminal', { proto: 1, code: '', device: { model: 'mock-phone (level4)', os: 'node', amplitude: true }, screen: { w: 2800, h: 1260 } });
const handPeer = new Peer('手势端', '/hand', { proto: 1, client: 'hand', camera: { w: 1280, h: 720, fps: 30 } });

const pose = { right: 0, forward: 0, spin: 0 };
const hand = { visible: true, nx: 0.5, ny: 0.5, grip: 0, roll: 0 };
const vib = {};
const screens = [];
let lastSet = {};
phone.handlers.push((m) => {
  if (m.t === 'vibrate') {
    const k = m.d.preset ?? (m.d.stop ? 'stop' : 'wave');
    vib[k] = (vib[k] ?? 0) + 1;
    if (k !== 'stop') log(`📳 vibrate ${k}`);
  } else if (m.t === 'screen') {
    screens.push(m.d);
    log(`📱 screen ${m.d.id} theme=${m.d.theme} 控件 ${m.d.widgets.map((w) => `${w.id}:${w.type}${w.value !== undefined ? `=${w.value}` : ''}`).join(' ')}`);
  } else if (m.t === 'set') {
    lastSet = { ...lastSet, ...m.d };
    log(`📱 set ${JSON.stringify(m.d)}`);
  } else if (m.t === 'error') log(`📱 error ${JSON.stringify(m.d)}`);
});

let pumping = true;
async function pump() {
  while (pumping) {
    phone.send('motion', motionFor(pose));
    // hand.jitter = { pos: 米, deg: 度 } 时，在原地随机抖（模拟手势识别的噪声）
    const jit = hand.jitter;
    const jx = jit ? ((Math.random() - 0.5) * 2 * jit.pos) / 2.6 : 0;
    const jy = jit ? ((Math.random() - 0.5) * 2 * jit.pos) / 1.7 : 0;
    const jr = jit ? (Math.random() - 0.5) * 2 * jit.deg : 0;
    const x = 0.5 + (hand.nx + jx - 0.5) * 0.5625;
    const y = 0.5 + (hand.ny + jy - 0.5) * 0.8;
    let r = (((hand.roll + jr) * D + Math.PI) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI) - Math.PI;
    if (r <= -Math.PI) r += 2 * Math.PI;
    handPeer.send('hand', { hands: hand.visible ? [{ x: clamp(x), y: clamp(y), size: 0.2, pinch: 0.05, grip: hand.grip, roll: r }] : [] });
    await sleep(33);
  }
}
const clamp = (v) => Math.max(0, Math.min(1, v));

// ---------------------------------------------------------------------------
// 关卡状态
// ---------------------------------------------------------------------------
let state = null;
function read() {
  try {
    state = JSON.parse(fs.readFileSync(STATE, 'utf8'));
  } catch {}
  return state;
}
async function until(pred, what, timeout = 8000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const s = read();
    if (s && pred(s)) return s;
    await sleep(50);
  }
  check(false, `等待：${what}`, `超时 ${timeout}ms；${brief(read())}`);
  throw new Error(`超时：${what}`);
}
const brief = (s) => (s ? `step=${s.step} held=${s.held} hov=${s.hovered} robot=(${s.robot.x.toFixed(3)},${s.robot.y.toFixed(3)},${s.robot.roll.toFixed(1)}°) thr=${s.thrusters.ready ? 'on' : 'off'} tilt=(${s.thrusters.tiltX.toFixed(1)},${s.thrusters.tiltY.toFixed(1)}) spin=${s.thrusters.spin.toFixed(1)} carry=${s.carry.toFixed(2)}` : '无状态');
/** 等到条件成立再记通过；超时记失败（状态文件每 0.1 秒更新，Unity 偶尔卡一下，不能只读一次） */
async function expect(pred, what, detail, timeout = 2500) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const s = read();
    if (s && pred(s)) return check(true, what, detail?.(s));
    await sleep(50);
  }
  return check(false, what, detail?.(read()));
}
/** 等 Unity 再跑 seconds 秒后读状态（用于检查「什么都不该发生」） */
async function later(seconds) {
  const start = read()?.time ?? 0;
  await until((s) => s.time >= start + seconds, `状态更新 ${seconds} 秒`, seconds * 1000 + 6000);
  return state;
}
const st = (id) => state.structures.find((s) => s.id === id);

async function ramp(obj, target, ms) {
  const from = { ...obj };
  const n = Math.max(1, Math.round(ms / 33));
  for (let i = 1; i <= n; i++) {
    for (const k of Object.keys(target)) obj[k] = from[k] + (target[k] - from[k]) * (i / n);
    await sleep(33);
  }
}
const setPose = (p, ms = 500) => ramp(pose, { right: 0, forward: 0, spin: 0, ...p }, ms);
const neutral = (ms = 500) => setPose({}, ms);

/** 张开手对准一个结构，直到 PC 报告对准 */
async function aim(id) {
  hand.grip = 0;
  for (let attempt = 0; attempt < 4; attempt++) {
    read();
    const [tx, ty] = st(id).target;
    await ramp(hand, { nx: tx, ny: ty }, 450);
    try {
      await until((s) => s.hovered === id, `机械爪对准 ${id}`, 1500);
      return;
    } catch {
      failed--; // 重试不算失败
      checks.pop();
    }
  }
  check(false, `对准 ${id}`);
  throw new Error(`对不准 ${id}`);
}
async function grab(id) {
  await aim(id);
  await later(0.25); // 等手的平滑跟上再握拳：握住以后手还在滑，会把机器人反推开
  hand.grip = 1;
  await until((s) => s.held === id, `抓住 ${id}`, 2500);
}
async function release() {
  hand.grip = 0;
  await until((s) => s.held === null, '松手', 2500);
}
const rotCW = ([x, y], deg) => [x * Math.cos(deg * D) + y * Math.sin(deg * D), -x * Math.sin(deg * D) + y * Math.cos(deg * D)];
/** 像玩家一样飞：手机朝目标点（机器人画面坐标，target(s) 给出）倾、朝 0° 转，直到 stop(s) 成立 */
async function steerTo(target, stop) {
  const deadTilt = 3, deadSpin = 5; // EvaThrusters 的死区（度）
  for (let i = 0; i < 600; i++) {
    const s = read();
    if (stop(s)) return;
    const [vx, vy] = target(s);
    const dist = Math.hypot(vx, vy);
    const roll = s.robot.roll;
    const tilt = dist < 0.01 ? 0 : Math.min(18, deadTilt + 1 + 40 * dist);
    const spin = Math.abs(roll) < 0.5 ? 0 : -Math.sign(roll) * Math.min(24, deadSpin + 1 + 0.8 * Math.abs(roll));
    await setPose({ right: dist > 0 ? (vx / dist) * tilt : 0, forward: dist > 0 ? (vy / dist) * tilt : 0, spin }, 60);
  }
}
/** 飞到面板平面上的 (x, y) 并转正，然后手机放回中立、等停住 */
async function flyTo(what, x, y, tol = 0.02) {
  const there = (s) => Math.hypot(x - s.robot.x, y - s.robot.y);
  await steerTo((s) => rotCW([x - s.robot.x, y - s.robot.y], -s.robot.roll), (s) => there(s) < tol && Math.abs(s.robot.roll) < 1);
  await neutral(150);
  return until((s) => there(s) < tol * 2 && Math.abs(s.robot.roll) < 2 && Math.hypot(s.robot.vx, s.robot.vy) < 0.01 && Math.abs(s.robot.rate) < 0.5, `${what}：飞到 (${x}, ${y}) 并停住`, 4000);
}
const flyHome = (what) => flyTo(what, 0, 0);
const vibCount = (k) => vib[k] ?? 0;

// ---------------------------------------------------------------------------
// 剧本
// ---------------------------------------------------------------------------
async function main() {
  phone.hello.code = CODE;
  await phone.open();
  await handPeer.open();
  pump();
  log('已连接手机和手势端，配对码', CODE);

  // 等待接入 → 对位
  await until((s) => s.step === 'Align', '手机校准后进入对位', 6000);
  check(screens.some((s) => s.id === 'eva' && s.widgets.some((w) => w.id === 'thrust' && w.type === 'led')), '手机收到第四关界面（状态 + 推进器指示灯）');
  check(state.thrusters.source === 'Phone' && state.thrusters.ready, '推进器来源是手机且在线');
  const v0 = state.view;
  check(Math.abs(state.robot.roll + 90) < 1 && v0[0] > 1 && v0[1] > 0.5, '开局面板在画面右上方、横过来 90°', `view=${v0.map((v) => v.toFixed(2))} roll=${state.robot.roll.toFixed(0)}`);

  await shot('l4-01-start');
  // 方向核对：右倾，面板应该往画面左边走（机器人向右）
  await setPose({ right: 18 }, 300);
  await expect((s) => s.view[0] < v0[0] - 0.15 && Math.abs(s.view[1] - v0[1]) < 0.12, '右倾 → 机器人向右平移（面板在画面里左移）', (s) => `view ${v0[0].toFixed(2)} → ${s.view[0].toFixed(2)}`);
  await neutral(200);
  const r0 = read().robot.roll;
  await setPose({ spin: 22 }, 300);
  await expect((s) => s.robot.roll > r0 + 5, '对位时平移和翻滚一开始就都能用：顺时针转手机 → 机器人顺时针翻滚', (s) => `roll ${r0.toFixed(0)} → ${s.robot.roll.toFixed(0)}`);
  await neutral(200);
  const v1 = read().view;
  await setPose({ forward: 18 }, 300);
  await expect((s) => s.view[1] < v1[1] - 0.1, '前倾 → 机器人向上平移（面板在画面里下移）', (s) => `view y ${v1[1].toFixed(2)} → ${s.view[1].toFixed(2)}`);
  await shot('l4-02-roll');
  // 像玩家一样同时平移和翻滚，把面板飞进对位框并转正：进框、转正就完成，不吸附
  const tickBefore = vibCount('tick');
  await steerTo((s) => s.view, (s) => s.step !== 'Align');
  const done = await until((s) => s.step === 'ArmCalibrate', '面板进框、文字转正后对位完成', 3000);
  check(vibCount('tick') > tickBefore, '对位完成时手机 tick');
  check(Math.hypot(done.view[0], done.view[1]) <= 0.13 && Math.abs(done.robot.roll) <= 5.5 && (Math.hypot(done.view[0], done.view[1]) > 0.004 || Math.abs(done.robot.roll) > 0.05), '对位完成时不吸附：机器人停在自己飞到的地方', `偏 ${Math.hypot(done.view[0], done.view[1]).toFixed(3)} m，翻滚 ${done.robot.roll.toFixed(1)}°`);
  await flyHome('对位之后');

  // 机械臂接入：手举到中间保持不动
  hand.nx = 0.5;
  hand.ny = 0.5;
  hand.grip = 0;
  await until((s) => s.step === 'Knobs', '手势校准完成，进入快拆旋钮', 5000);
  check(state.arm.ready, '手势校准完成');

  // 对位之后不抓东西时自由飞行：倾斜 → 平移速度，转动 → 翻滚角速度（上限低），回中立停住；没有自动回正
  const f0 = { ...read().robot };
  await setPose({ right: 15 }, 200);
  await expect((s) => s.robot.x > f0.x + 0.08, '修理阶段不抓东西时：右倾 → 机器人向右飞（不再锁在工作位置）', (s) => `x ${f0.x.toFixed(3)} → ${s.robot.x.toFixed(3)}`);
  await neutral(150);
  await expect((s) => Math.hypot(s.robot.vx, s.robot.vy) < 0.005, '手机回中立 → 机器人自动阻尼停住', (s) => `速度 ${Math.hypot(s.robot.vx, s.robot.vy).toFixed(3)} m/s`);
  const away = { ...state.robot };
  await later(0.8);
  check(Math.hypot(state.robot.x - away.x, state.robot.y - away.y) < 0.005 && Math.hypot(away.x, away.y) > 0.05, '停下后不会自动回正', `离工作位置 ${Math.hypot(state.robot.x, state.robot.y).toFixed(3)} m`);
  // 机器人往右飞开后，最左边的旋钮到了画面边上：手指得到就抓得到（没有“够不着”的判定）
  await grab('Knob1');
  check(state.held === 'Knob1', '手能指到的结构都能抓（没有“够不着”的判定）', `held=${state.held}`);
  await release();
  await setPose({ spin: 30 }, 150);
  let maxRate = 0;
  const rateEnd = Date.now() + 1800;
  while (Date.now() < rateEnd) {
    maxRate = Math.max(maxRate, Math.abs(read().robot.rate));
    await sleep(50);
  }
  check(maxRate > 12 && maxRate <= 15.3 && state.robot.roll > 5, '转手机到满量程 → 机器人顺时针翻滚，角速度上限约 15°/s', `最大 ${maxRate.toFixed(1)}°/s，roll=${state.robot.roll.toFixed(1)}°`);
  await flyHome('自由飞行检查后');
  check(true, '倾斜、转动手机能自己飞回工作位置并转正');
  await aim('Knob1');
  await shot('l4-03-knobs');

  // 2 快拆旋钮（轻·旋转，逆时针 90°）：握拳拧 → 张开回位 → 再拧
  for (const id of ['Knob1', 'Knob2']) {
    await grab(id);
    const k0 = { ...state.robot };
    // Knob2 拧的时候手顺带平移 26 cm（真机上手心会跟着手腕甩）：平移余量按手腕转速放大，把它吸收掉
    await ramp(hand, id === 'Knob2' ? { roll: -50, nx: hand.nx + 0.1 } : { roll: -50 }, 600);
    await expect((s) => Math.abs(st(id).progress - 50) < 6, `${id} 跟着手转（轻结构直接跟手）`, (s) => `progress=${st(id).progress.toFixed(1)}`);
    await later(0.4); // 停手后余量往回缩，也不能补推
    check(Math.hypot(state.robot.x - k0.x, state.robot.y - k0.y) < 0.002 && Math.abs(state.robot.roll - k0.roll) < 0.2, id === 'Knob2' ? 'Knob2 拧的时候手顺带平移了 26 cm（手心跟着手腕甩）：余量按手腕转速放大，机器人不动' : `${id} 是轻结构，机器人不受影响`, `位移 ${Math.hypot(state.robot.x - k0.x, state.robot.y - k0.y).toFixed(3)} m`);
    if (id === 'Knob1') {
      // 抓着结构时推进器照样推动机器人（不锁任何方向）；平移不会让旋钮转（往旋钮那边飞，免得机械臂伸到头）
      await later(0.4); // 等手腕扭转的平滑跟上，免得把它算成平移带来的转动
      const p0 = st(id).progress;
      await setPose({ right: -15 }, 200);
      await later(0.5);
      await neutral(150);
      await expect((s) => s.robot.x < k0.x - 0.03 && Math.abs(st(id).progress - p0) < 0.5, '抓着结构时推进器照样推动机器人（不锁），平移不让旋钮转', (s) => `左移 ${(k0.x - s.robot.x).toFixed(3)} m，旋钮 ${p0.toFixed(1)} → ${st(id).progress.toFixed(1)}`);
      // 张开手、手腕转回来、再握拳接着拧
      await release();
      await ramp(hand, { roll: 0 }, 400);
      await grab(id);
      // 快速拧（真机上手势约 10 Hz 更新，快速拧手腕一次跳将近 40°）不算跳变：旋钮一下跟着转 40°，拧开
      const q0 = st(id).progress;
      hand.roll = -40;
      await expect((s) => st(id).done || st(id).progress > q0 + 30, `${id} 快速拧手腕（一次跳 40°）不算跳变：旋钮跟着转`, (s) => `旋钮 ${q0.toFixed(1)} → ${st(id).done ? '拧开' : st(id).progress.toFixed(1)}`);
      if (!st(id).done) await ramp(hand, { roll: -90 }, 500); // 没跟上就接着拧，好让后面的检查继续
    } else {
      // 棘轮：不松手往回转（顺时针 40°）只打滑——旋钮不倒转，机器人也不受力；再逆时针拧，接着往前转到头
      await later(0.3);
      const p1 = st(id).progress;
      const b1 = { ...state.robot };
      await ramp(hand, { roll: -10 }, 500);
      await later(0.4);
      check(state.held === id && Math.abs(st(id).progress - p1) < 1 && Math.abs(state.robot.roll - b1.roll) < 0.5 && Math.hypot(state.robot.x - b1.x, state.robot.y - b1.y) < 0.005, `${id} 是棘轮：不松手往回转只打滑，旋钮不倒转、机器人不受力`, `旋钮 ${p1.toFixed(1)} → ${st(id).progress.toFixed(1)}，翻滚 ${(state.robot.roll - b1.roll).toFixed(2)}°`);
      // 再逆时针拧到还差 10°，然后一下拧 40°（拧过头 30°）：到位那一帧直接锁上松手，多拧的不推机器人
      await ramp(hand, { roll: -40 }, 400);
      await expect((s) => Math.abs(st(id).progress - 80) < 4, `${id} 接着往前拧：棘轮往前照样跟手`, (s) => `progress=${st(id).progress.toFixed(1)}`);
      const b2 = { ...state.robot };
      hand.roll = -80;
      await until((s) => st(id).done, `${id} 拧开`, 2000);
      await later(0.3);
      check(Math.abs(state.robot.roll - b2.roll) < 0.5 && Math.hypot(state.robot.x - b2.x, state.robot.y - b2.y) < 0.01, `${id} 拧过头（还差 10° 一下拧了 40°）：到位那一帧多拧的不推机器人`, `翻滚 ${(state.robot.roll - b2.roll).toFixed(2)}°，位移 ${Math.hypot(state.robot.x - b2.x, state.robot.y - b2.y).toFixed(3)} m`);
    }
    await until((s) => st(id).done, `${id} 拧开`, 2000);
    if (id === 'Knob1') {
      // 一个结构到位后握着拳对准下一个，不会接着抓：要先张开、再握拳
      const [k2x, k2y] = st('Knob2').target;
      await ramp(hand, { nx: k2x, ny: k2y }, 400);
      await later(0.8);
      check(state.held === null && state.hovered === 'Knob2', '一个结构到位后握着拳对准下一个也不会抓：要先张开再握拳', `held=${state.held} hovered=${state.hovered}`);
    }
    hand.grip = 0;
    await ramp(hand, { roll: 0 }, 300);
  }
  await until((s) => s.step === 'Cover', '两颗旋钮都拧开，进入盖板', 2000);
  await flyHome('旋钮之后');

  // 3 检修盖板（轻·滑动，往下拉 62cm）
  await grab('ServiceCover');
  const c0 = { ...state.robot };
  // 快速往下拉一把（真机上手势约 10 Hz 更新，快速拉动时手心一次跳 40 cm 左右）不算跳变：盖板跟着走
  hand.ny += 0.4 / 1.7;
  await expect((s) => st('ServiceCover').progress > 0.3, '快速往下拉（手心一次跳 40 cm）不算跳变：盖板跟着走', (s) => `进度 ${st('ServiceCover').progress.toFixed(2)} m`);
  // 拉的时候手势跟踪丢了 0.3 秒，这期间手又往下拉了 15 cm：重新跟上后盖板照样跟着走（轻结构），机器人不被推
  await later(0.3);
  const lp0 = st('ServiceCover').progress;
  const lr0 = { ...state.robot };
  hand.visible = false;
  await later(0.3);
  hand.ny += 0.15 / 1.7;
  hand.visible = true;
  await later(0.6);
  check(st('ServiceCover').progress > lp0 + 0.1 && Math.hypot(state.robot.x - lr0.x, state.robot.y - lr0.y) < 0.01, '拉的时候跟踪丢了、手又拉了 15 cm：重新跟上后盖板照样跟着走，机器人不被推', `盖板 ${lp0.toFixed(2)} → ${st('ServiceCover').progress.toFixed(2)} m，机器人 ${Math.hypot(state.robot.x - lr0.x, state.robot.y - lr0.y).toFixed(3)} m`);
  await ramp(hand, { ny: hand.ny + (0.62 - st('ServiceCover').progress) / 1.7 + 0.03 }, 700);
  await until((s) => st('ServiceCover').done, '盖板拉到底', 2000);
  // 拉到底的那一帧手多出来的一点会顶到止挡、把机器人轻轻反推（跟不上的部分），所以留一点余量
  const coverShift = Math.hypot(state.robot.x - c0.x, state.robot.y - c0.y);
  check(coverShift < 0.015, '盖板是轻结构：沿导轨拉时机器人基本不动', `位移 ${coverShift.toFixed(3)} m`);
  hand.grip = 0;
  await until((s) => s.step === 'Module', '进入卡歪的模块', 2000);

  // 4 卡歪的模块（重·滑动，往左推 28cm）
  // 4a 不补偿：模块不动，机器人被推向右；松手后不回正，自己飞回来
  await sleep(300);
  await grab('Module');
  const m0 = { ...state.robot };
  const hx = hand.nx;
  await ramp(hand, { nx: hx - 0.1 }, 900);
  await expect((s) => st('Module').progress < 0.01 && s.robot.x > m0.x + 0.2, '不补偿时：模块不动，机器人被推向右', (s) => `module=${st('Module').progress.toFixed(3)} 推开=${(s.robot.x - m0.x).toFixed(3)}`);
  await shot('l4-04-pushed');
  await release();
  const pushedAt = { ...state.robot };
  await later(1.0);
  check(Math.hypot(state.robot.x - pushedAt.x, state.robot.y - pushedAt.y) < 0.005, '松手后不自动回正：机器人留在被推开的位置', `x=${state.robot.x.toFixed(3)}`);
  await flyHome('模块 4a');
  // 4b 手推到活动范围边上也不脱手：手指不到更远的地方，机器人也就只会被推开那么远
  await grab('Module');
  const m1 = { ...state.robot };
  await ramp(hand, { nx: 0 }, 1600);
  await later(0.5);
  check(state.held === 'Module' && st('Module').progress < 0.005 && state.robot.x > m1.x + 0.6, '手推到活动范围边上：模块不动，机器人被推开，但不会脱手', `held=${state.held} 推开 ${(state.robot.x - m1.x).toFixed(2)} m`);
  // 机械臂伸到头时推进器还往外飞：被机械臂拽住，不脱手
  await setPose({ right: 18 }, 300);
  await later(1.0);
  check(state.held === 'Module' && state.armStretched && Math.abs(state.gripLocal[0]) > 1.25 && Math.hypot(state.robot.vx, state.robot.vy) < 0.05, '机械臂伸到头时往外飞：被机械臂拽住，不会脱手', `held=${state.held} 抓取点画面坐标 (${state.gripLocal.map((v) => v.toFixed(2))})，速度 ${Math.hypot(state.robot.vx, state.robot.vy).toFixed(3)}`);
  await neutral(200);
  await release();
  await ramp(hand, { nx: 0.5 }, 300);
  await flyHome('模块 4b');
  // 4c 不锁方向：抓着模块往前倾，机器人照样往上飞，模块不动（只能沿导轨走）
  const confirmBefore = vibCount('confirm');
  await grab('Module');
  const m2 = { ...state.robot };
  // 手抖：抓着时手在原地随机抖 ±1.5 cm、±3°（比真机还厉害），机械臂余量吸收，机器人基本不动
  hand.jitter = { pos: 0.015, deg: 3 };
  await later(2.0);
  hand.jitter = null;
  await later(0.3);
  check(Math.hypot(state.robot.x - m2.x, state.robot.y - m2.y) < 0.01 && Math.abs(state.robot.roll - m2.roll) < 1, '手抖（±1.5 cm、±3°）时机器人基本不动（机械臂余量吸收）', `位移 ${Math.hypot(state.robot.x - m2.x, state.robot.y - m2.y).toFixed(3)} m，翻滚 ${(state.robot.roll - m2.roll).toFixed(2)}°`);
  // 手势跟踪丢失 0.3 秒，重新出现时手的位置跳了约 10 cm（再丢一次跳回去）：跳变不推机器人（全程盯着最大位移）
  const lost0 = { ...state.robot };
  let lostMax = 0;
  const watchLost = async (seconds) => {
    const end = Date.now() + seconds * 1000;
    while (Date.now() < end) {
      lostMax = Math.max(lostMax, Math.hypot(state.robot.x - lost0.x, state.robot.y - lost0.y));
      await later(0.05);
    }
  };
  for (const jump of [0.04, -0.04]) {
    hand.visible = false;
    await watchLost(0.3);
    hand.nx += jump;
    hand.visible = true;
    await watchLost(0.6);
  }
  check(lostMax < 0.01 && state.held === 'Module', '手势跟踪丢失后重新跟上，手的跳变不推机器人', `最大位移 ${lostMax.toFixed(3)} m`);
  // 识别跳变（握拳张开那一下之类）：手心一帧跳出去 91 cm、手腕一下跳 70°，都和跟踪丢失一样处理，不推机器人
  const jump0 = { ...state.robot };
  let jumpMax = 0;
  let jumpRoll = 0;
  const watchJump = async (seconds) => {
    const end = Date.now() + seconds * 1000;
    while (Date.now() < end) {
      jumpMax = Math.max(jumpMax, Math.hypot(state.robot.x - jump0.x, state.robot.y - jump0.y));
      jumpRoll = Math.max(jumpRoll, Math.abs(state.robot.roll - jump0.roll));
      await later(0.05);
    }
  };
  for (const [k, v] of [['nx', 0.35], ['nx', -0.35], ['roll', -70], ['roll', 70]]) {
    hand[k] += v;
    await watchJump(0.7);
  }
  check(jumpMax < 0.01 && jumpRoll < 0.5 && state.held === 'Module', '识别跳变（手心一帧跳 91 cm、手腕一下跳 70°）不推机器人', `最大位移 ${jumpMax.toFixed(3)} m，最大翻滚 ${jumpRoll.toFixed(2)}°`);
  // 快但正常的推（约 1.5 m/s）不算跳变：照样把机器人推开
  const fast0 = { ...state.robot };
  await ramp(hand, { nx: hand.nx - 0.12 }, 200);
  await expect((s) => s.robot.x > fast0.x + 0.15, '手快速但正常地推（约 1.5 m/s）不算跳变：机器人照样被推开', (s) => `推开 ${(s.robot.x - fast0.x).toFixed(3)} m`);
  await ramp(hand, { nx: hand.nx + 0.12 }, 600);
  await later(0.5);
  await setPose({ forward: 15 }, 200);
  await later(0.5);
  await neutral(150);
  await expect((s) => s.robot.y > m2.y + 0.04 && st('Module').progress < 0.005 && Math.hypot(s.robot.vx, s.robot.vy) < 0.01, '抓着模块往前倾：机器人照样往上飞（不锁 y），模块不动', (s) => `上移 ${(s.robot.y - m2.y).toFixed(3)} m，module=${st('Module').progress.toFixed(3)}`);
  // 机械手也不锁方向：抓着重滑块时手往上移，滑块不动，机器人被反推往下；拧手腕，机器人绕抓取点反向转
  const h0 = { ...state.robot };
  await ramp(hand, { ny: hand.ny - 0.07 }, 300);
  await expect((s) => s.robot.y < h0.y - 0.05 && st('Module').progress < 0.005 && s.held === 'Module', '抓着重滑块时手往上移：滑块不动，机器人被反推往下（机械手不锁方向）', (s) => `下移 ${(h0.y - s.robot.y).toFixed(3)} m`);
  const h1 = { ...state.robot };
  await ramp(hand, { roll: -25 }, 400);
  await expect((s) => s.robot.roll > h1.roll + 12 && Math.hypot(s.robot.x - h1.x, s.robot.y - h1.y) > 0.05 && st('Module').progress < 0.005, '抓着重滑块时拧手腕：滑块不转，机器人绕抓取点反向转', (s) => `翻滚 ${(s.robot.roll - h1.roll).toFixed(1)}°，位移 ${Math.hypot(s.robot.x - h1.x, s.robot.y - h1.y).toFixed(3)} m`);
  // 先把手腕转回来，再把手移回去：转手腕的同时平移，平移会按手腕转速被余量吸收一部分（手心跟着手腕甩，不算推）
  await ramp(hand, { roll: 0 }, 400);
  await later(0.4);
  await ramp(hand, { ny: hand.ny + 0.07 }, 400);
  await expect((s) => Math.abs(s.robot.roll - h0.roll) < 7 && Math.hypot(s.robot.x - h0.x, s.robot.y - h0.y) < 0.08, '手腕转回来、手移回原处，机器人也回到原处附近（差在机械臂余量以内）', (s) => `差 ${Math.hypot(s.robot.x - h0.x, s.robot.y - h0.y).toFixed(3)} m，${(s.robot.roll - h0.roll).toFixed(1)}°`);
  // 再往左倾：推进器带着机器人和模块一起往左，手相对身子不动
  const m3 = { ...state.robot };
  const reach3 = state.armReach;
  await setPose({ right: -20 }, 300);
  await expect((s) => st('Module').progress > 0.08 && Math.abs(m3.x - s.robot.x - st('Module').progress) < 0.02, '推进器带着走：模块和机器人一起往左，走的距离一样', (s) => `module=${st('Module').progress.toFixed(3)} 机器人左移=${(m3.x - s.robot.x).toFixed(3)}`);
  check(Math.abs(state.armReach - reach3) < 0.02, '沿导轨带着走时机械臂伸出的长度不变（手相对身子不动）', `${reach3.toFixed(3)} → ${state.armReach.toFixed(3)} m`);
  await until((s) => st('Module').done, '模块推回卡槽', 3000);
  check(vibCount('confirm') > confirmBefore, '模块到位时手机 confirm');
  hand.grip = 0;
  await neutral(200);
  await until((s) => s.step === 'Baffle', '进入弹性挡板', 3000);
  await flyHome('模块到位后');

  // 5 弹性挡板（弹性·滑动，沿往左拐 90° 的弯导轨走约 57cm，到头保持 2 秒）：握住后手别动，靠推进器带着走
  // steer：每 60ms 按挡板当前的前进方向摆一次手机（follow），或者一直只前倾
  const steer = async (id, follow, steps, tilt = 20) => {
    for (let i = 0; i < steps && !st(id).done; i++) {
      const [dx, dy] = st(id).dir;
      await setPose(follow ? { right: dx * tilt, forward: dy * tilt } : { forward: tilt }, 60);
      read();
    }
  };
  // 不锁方向以后，机器人要自己飞到挡板附近干活（从工作位置伸手刚好够得着，没有余量）
  await flyTo('靠近挡板', 0.55, -0.15);
  // 5a 只前倾、不跟着导轨转：直道上带得动，过弯后推进方向不对，顶不过回弹力，停在半路
  await grab('ElasticBaffle');
  const b0 = { ...state.robot };
  await steer('ElasticBaffle', false, 8);
  await expect(() => st('ElasticBaffle').progress > 0.1, '前倾时推进器带着挡板沿导轨往上走', () => `progress=${st('ElasticBaffle').progress.toFixed(3)}`);
  check(state.robot.y > b0.y + 0.05, '机器人跟着挡板一起走（不是手伸出去）', `机器人上移 ${(state.robot.y - b0.y).toFixed(3)} m`);
  await steer('ElasticBaffle', false, 30);
  const stuck = st('ElasticBaffle');
  check(stuck.progress < stuck.travel - 0.06 && stuck.dir[0] < -0.5, '只前倾不跟着转：过了弯顶不过回弹力，挡板停在半路', `progress=${stuck.progress.toFixed(2)}/${stuck.travel.toFixed(2)} 方向=(${stuck.dir.map((v) => v.toFixed(2))})`);
  const half = stuck.progress;
  await neutral(200);
  await expect(() => st('ElasticBaffle').progress < half - 0.05, '推进不够时挡板连人一起往回弹', () => `${half.toFixed(3)} → ${st('ElasticBaffle').progress.toFixed(3)}`);
  await release();
  await until((s) => st('ElasticBaffle').progress < 0.01, '松手后挡板整段弹回', 1500);
  await flyTo('挡板 5a 后回到挡板附近', 0.55, -0.15);
  // 5b 手机跟着导轨的方向转（前倾 → 左倾），一路顶过回弹力推到头
  await grab('ElasticBaffle');
  const travelB = st('ElasticBaffle').travel;
  for (let i = 0; i < 160 && st('ElasticBaffle').progress < travelB - 0.02; i++) await steer('ElasticBaffle', true, 1, 24);
  // 到头以后把推进减到刚好顶住回弹力：推多了机器人会自己往前飘，推少了挡板往回退
  const [ex, ey] = st('ElasticBaffle').dir;
  await setPose({ right: ex * 14.5, forward: ey * 14.5 }, 150);
  await until((s) => st('ElasticBaffle').progress > travelB - 0.03, '推进方向跟着导轨转：挡板一路推到终点区', 1500);
  check(state.thrusters.tiltX < -10 && st('ElasticBaffle').dir[0] < -0.95, '推到头时导轨朝左，手机也已经从前倾转成左倾', `倾斜 (${state.thrusters.tiltX.toFixed(0)}, ${state.thrusters.tiltY.toFixed(0)})`);
  const holdStart = Date.now();
  shot('l4-06-baffle');
  await until((s) => st('ElasticBaffle').done, '保持 2 秒后锁扣扣上', 4000);
  const held = (Date.now() - holdStart) / 1000;
  check(held > 1.5 && held < 3.2, '弹性挡板要在终点保持约 2 秒', `${held.toFixed(1)} 秒`);
  hand.grip = 0;
  await neutral(300);
  await until((s) => s.step === 'Ring', '进入锁定环', 3000);
  await flyHome('挡板到位后');

  // 暂停：手机切到后台
  phone.send('lifecycle', { state: 'background' });
  await until((s) => s.paused, '手机切到后台时暂停', 2000);
  check(true, '后台暂停');
  phone.send('lifecycle', { state: 'active' });
  await until((s) => !s.paused, '回到前台继续', 2000);

  // 6 锁定环（重·旋转，逆时针转一整圈 360°）
  // 6a 手腕自己拧：锁定环不转，机器人反而顺时针翻滚；翻滚不设上限，拧过 30° 也不脱手
  const warnBefore = vibCount('warn');
  const impact2 = vibCount('impact');
  await grab('LockRing');
  const ring0 = { ...state.robot };
  await ramp(hand, { roll: -26 }, 700);
  await expect((s) => s.robot.roll > ring0.roll + 17 && st('LockRing').progress < 2, '手腕拧不动锁定环：锁定环不转，机器人反而顺时针翻滚', (s) => `翻滚 ${(s.robot.roll - ring0.roll).toFixed(1)}° ring=${st('LockRing').progress.toFixed(1)}`);
  await shot('l4-07-rolled');
  await ramp(hand, { roll: -45 }, 500);
  await expect((s) => s.held === 'LockRing' && s.robot.roll > ring0.roll + 30, '翻滚不设上限：拧过 30° 还抓着，不会脱手', (s) => `held=${s.held} 翻滚 ${(s.robot.roll - ring0.roll).toFixed(1)}°`);
  check(vibCount('warn') === warnBefore && vibCount('impact') === impact2, '没有翻滚告警和脱手震动');
  await release();
  const rolledAt = state.robot.roll;
  await ramp(hand, { roll: 0 }, 300);
  await later(0.6);
  check(Math.abs(state.robot.roll - rolledAt) < 0.5 && state.robot.roll > ring0.roll + 30, '松手后不自动转正：机器人保持被拧歪的姿态', `roll=${state.robot.roll.toFixed(1)}°`);
  await flyHome('锁定环 6a');
  // 6b 不锁方向：抓着锁定环也能平移，平移不让锁定环转
  await grab('LockRing');
  const ring1 = { ...state.robot };
  await setPose({ right: 15 }, 200);
  await later(0.4);
  await neutral(150);
  await expect((s) => s.robot.x > ring1.x + 0.03 && st('LockRing').progress < 0.5 && Math.hypot(s.robot.vx, s.robot.vy) < 0.01, '抓着锁定环也能平移（不锁），平移不让锁定环转', (s) => `右移 ${(s.robot.x - ring1.x).toFixed(3)} m，ring=${st('LockRing').progress.toFixed(1)}`);
  // 机械手也不锁平移：抓着锁定环时手往右移，锁定环不转，机器人被反推往左
  const h2 = { ...state.robot };
  // 抓着旋转类结构时平移余量约 15 cm：小的平移被吸收，推得够远才反推
  await ramp(hand, { nx: hand.nx + 0.03 }, 300);
  await later(0.4);
  check(Math.hypot(state.robot.x - h2.x, state.robot.y - h2.y) < 0.01, '抓着锁定环时手小幅平移（8 cm）：被余量吸收，机器人不动', `位移 ${Math.hypot(state.robot.x - h2.x, state.robot.y - h2.y).toFixed(3)} m`);
  await ramp(hand, { nx: hand.nx + 0.09 }, 400);
  await expect((s) => s.robot.x < h2.x - 0.06 && st('LockRing').progress < 0.5, '抓着锁定环时手往右推得够远：锁定环不转，机器人被反推往左（机械手不锁方向）', (s) => `左移 ${(h2.x - s.robot.x).toFixed(3)} m`);
  await ramp(hand, { nx: hand.nx - 0.12 }, 400);
  // 手别动、逆时针转手机：机器人带着锁定环一起翻滚，转满一圈正好回到正立
  await setPose({ spin: -32 }, 300);
  await expect((s) => st('LockRing').progress > 20 && Math.abs(s.robot.roll - ring1.roll + st('LockRing').progress) < 2, '推进器带着走：机器人和锁定环一起逆时针转，转过的角度一样', (s) => `ring=${st('LockRing').progress.toFixed(1)}° 机器人翻滚 ${(s.robot.roll - ring1.roll).toFixed(1)}°`, 4000);
  await shot('l4-07b-ring-carry');
  await until((s) => st('LockRing').done, '锁定环转满一圈（360°）', 32000);
  check(Math.abs(state.robot.roll) < 4, '转满一圈后机器人回到正立', `roll=${state.robot.roll.toFixed(1)}°`);
  hand.grip = 0;
  await neutral(200);
  await ramp(hand, { roll: 0 }, 300);
  await until((s) => s.step === 'Antenna', '进入天线卡口', 3000);
  await flyHome('锁定环到位后');

  // 7 天线主轴：先滑进卡口（轻），再拧（重，偏心：翻滚 + 侧移）
  await grab('AntennaShaft');
  await ramp(hand, { nx: hand.nx - 0.62 / 2.6 - 0.02 }, 1300);
  await until((s) => s.antennaTwisting, '天线主轴滑进卡口', 2000);
  hand.grip = 0;
  await sleep(300);
  read();
  // 7a 手腕自己拧卡口：卡口不转，机器人绕卡口反向转（顺时针翻，卡口在下方，所以还往右漂）
  await grab('BayonetCollar');
  const a0 = { ...state.robot };
  await ramp(hand, { roll: -25 }, 600);
  await expect((s) => st('BayonetCollar').progress < 1 && s.robot.roll > a0.roll + 15 && s.robot.x > a0.x + 0.1, '手腕拧不动卡口：卡口不转，机器人绕卡口反向转（顺时针翻、往右漂）', (s) => `collar=${st('BayonetCollar').progress.toFixed(1)} 翻滚=${(s.robot.roll - a0.roll).toFixed(1)} 右漂=${(s.robot.x - a0.x).toFixed(3)}`);
  await shot('l4-08-collar');
  await release();
  await ramp(hand, { roll: 0 }, 300);
  await flyHome('天线 7a');
  // 7b 握住卡口、手别动，逆时针转手机：机器人带着卡口一起转，转满 60° 锁死；翻滚绕机械爪转，卡口在画面里不动
  await grab('BayonetCollar');
  const a1 = { ...state.robot };
  const g1 = state.gripLocal.slice();
  await setPose({ spin: -22 }, 300);
  await expect((s) => st('BayonetCollar').progress > 15 && Math.abs(s.robot.roll - a1.roll + st('BayonetCollar').progress) < 2, '推进器带着走：机器人和卡口一起逆时针转，转过的角度一样', (s) => `collar=${st('BayonetCollar').progress.toFixed(1)} 翻滚=${(s.robot.roll - a1.roll).toFixed(1)}`, 4000);
  check(Math.hypot(state.gripLocal[0] - g1[0], state.gripLocal[1] - g1[1]) < 0.01 && Math.hypot(state.robot.x - a1.x, state.robot.y - a1.y) > 0.05, '抓着结构时翻滚绕机械爪转（不绕屏幕中心）：机械爪在画面里不动，机器人绕着它转', `机械爪移动 ${Math.hypot(state.gripLocal[0] - g1[0], state.gripLocal[1] - g1[1]).toFixed(3)} m，机器人位移 ${Math.hypot(state.robot.x - a1.x, state.robot.y - a1.y).toFixed(3)} m`);
  await until((s) => st('BayonetCollar').done, '卡口拧到 60° 锁死', 9000);
  hand.grip = 0;
  await neutral(300);

  // 8 恢复链接
  await until((s) => s.step === 'Link', '进入恢复链接', 3000);
  await until((s) => s.step === 'Complete', '关卡完成', 6000);
  check(state.signal === 5, '信号满格');
  await shot('l4-09-complete');
  check(screens.at(-1)?.theme === 'normal', '完成后手机界面换回 normal 主题');

  // 断线重连：PC 重发界面
  const screenCount = screens.length;
  phone.close();
  await sleep(500);
  await phone.open();
  await sleep(1200);
  check(screens.length > screenCount, '重连后 PC 重发界面');
}

async function setup() {
  if (process.versions.node.split(".").map(Number)[0] < 23) throw new Error("需要 Node 23.6 或更高版本");
  // 刚进 Play 时 Unity 在重载脚本，Pipeline 会短暂连不上（EDITOR_NOT_RUNNING）：等一会儿再试
  let ready;
  for (let attempt = 0; ; attempt++) {
    try {
      ready = await evaluate(`var l = ${LEVEL}; return l == null ? "no-level" : UnityEngine.Application.isPlaying ? "ok" : "not-playing";`);
      break;
    } catch (e) {
      if (attempt >= 10 || !String(e.message).includes('EDITOR_NOT_RUNNING')) throw e;
      await sleep(2000);
    }
  }
  if (ready !== "ok") throw new Error(ready === "no-level" ? "当前场景里没有 EvaLevel：先打开 Level4Eva 场景" : "Unity 没在 Play：先进入 Play");
  CODE = await evaluate("return SignalLost.Prototypes.PhoneTerminal.Terminal.Instance.Code;");
  await evaluate(`SignalLost.Prototypes.Level4Eva.EvaLevel.StateFile = @"${STATE}"; ${LEVEL}.ResetLevel(); return "ok";`);
  await sleep(400);
}

async function teardown() {
  try {
    await evaluate("SignalLost.Prototypes.Level4Eva.EvaLevel.StateFile = null; return \"ok\";");
    if (SHOTS) await evaluate("UnityEditor.AssetDatabase.DeleteAsset(\"Assets/Shots\"); return \"ok\";");
  } catch {}
  fs.rmSync(STATE, { force: true });
  fs.rmSync(STATE + ".tmp", { force: true });
}

try {
  await setup();
  await main();
} catch (e) {
  console.log("中止：", e.message);
  failed++;
} finally {
  pumping = false;
  await sleep(100);
  phone.close();
  handPeer.close();
  await teardown();
  console.log(`
通过 ${checks.filter((c) => c.ok).length} / ${checks.length}${failed ? `，失败 ${failed}` : ""}`);
  console.log("震动统计", JSON.stringify(vib));
  process.exit(failed ? 1 : 0);
}
