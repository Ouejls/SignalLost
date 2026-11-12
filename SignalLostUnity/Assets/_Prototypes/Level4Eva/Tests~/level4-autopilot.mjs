// 关卡 4 自动联调：同时扮演手机（/terminal，发 motion）和手势端（/hand，发 hand），像玩家一样走完整关并检查 PC 的回应。
//
// 用法（Unity 打开 Level4Eva 场景并进入 Play；不要同时开着真的手势控制台和手机，它们会把模拟连接顶掉）：
//   node level4-autopilot.mjs [--project <SignalLostUnity 路径>] [--shots <截图目录>] [--host 127.0.0.1] [--port 8765]
// 需要 Node 23.6+（自带 WebSocket）和 Unity CLI（unity，用 script eval 读配对码、打开状态文件、重置关卡）。
// 关卡状态从 Unity 每 0.1 秒写的 JSON 文件读（EvaLevel.StateFile，默认关闭，脚本开始时打开、结束时关掉）。
// 全部通过时退出码为 0。检查项：对位的方向映射和吸附、对位后不抓东西时的自由飞行（平移速度、翻滚角速度上限、
// 回中立停住）、够不着的结构抓不到、轻结构直接跟手且抓着时机器人不动、重结构用手推只会把机器人推开、抓住后推进器带着
// 机器人和结构一起走（手相对身子不动）、松手和脱手后不回正（自己飞回来）、抓取点离机器人超过可达半径时脱手（翻滚不设上限）、弹性挡板的弯导轨
// （推进方向要跟着转、要顶过回弹力）和保持、锁定环转一整圈（转完机器人回到正立）、偏心卡口要翻滚 + 平移一起推、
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
    const x = 0.5 + (hand.nx - 0.5) * 0.5625;
    const y = 0.5 + (hand.ny - 0.5) * 0.8;
    let r = ((hand.roll * D + Math.PI) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI) - Math.PI;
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
const brief = (s) => (s ? `step=${s.step} held=${s.held} hov=${s.hovered} robot=(${s.robot.x.toFixed(3)},${s.robot.y.toFixed(3)},${s.robot.roll.toFixed(1)}°) moving=${s.robot.moving} thr=${s.thrusters.ready ? 'on' : 'off'} tilt=(${s.thrusters.tiltX.toFixed(1)},${s.thrusters.tiltY.toFixed(1)}) spin=${s.thrusters.spin.toFixed(1)} carry=${s.carry.toFixed(2)}` : '无状态');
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
  hand.grip = 1;
  await until((s) => s.held === id, `抓住 ${id}`, 2500);
}
async function release() {
  hand.grip = 0;
  await until((s) => s.held === null, '松手', 2500);
}
/** 不抓东西时像玩家一样把机器人飞回工作位置并转正：手机朝工作位置倾、朝 0° 转，到了以后放回中立 */
async function flyHome(what, tol = 0.02, rollTol = 1) {
  const deadTilt = 3, deadSpin = 5; // EvaThrusters 的死区（度）
  for (let i = 0; i < 400; i++) {
    const s = read();
    const [vx, vy] = s.view; // 工作位置在机器人画面里的位置（米）
    const dist = Math.hypot(vx, vy);
    const roll = s.robot.roll;
    if (dist < tol && Math.abs(roll) < rollTol) break;
    const tilt = dist < tol ? 0 : Math.min(18, deadTilt + 1 + 40 * dist);
    const spin = Math.abs(roll) < rollTol ? 0 : -Math.sign(roll) * Math.min(24, deadSpin + 1 + 0.8 * Math.abs(roll));
    await setPose({ right: dist > 0 ? (vx / dist) * tilt : 0, forward: dist > 0 ? (vy / dist) * tilt : 0, spin }, 60);
  }
  await neutral(150);
  return until(
    (s) => Math.hypot(s.view[0], s.view[1]) < tol * 2 && Math.abs(s.robot.roll) < rollTol * 2 && Math.hypot(s.robot.vx, s.robot.vy) < 0.01 && Math.abs(s.robot.rate) < 0.5,
    `${what}：飞回工作位置并停住`,
    4000,
  );
}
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
  // 方向核对：右倾 1 秒，面板应该往画面左边走（机器人向右）
  await setPose({ right: 18 }, 300);
  await expect((s) => s.view[0] < v0[0] - 0.15 && Math.abs(s.view[1] - v0[1]) < 0.12, '右倾 → 机器人向右平移（面板在画面里左移）', (s) => `view ${v0[0].toFixed(2)} → ${s.view[0].toFixed(2)}`);
  await setPose({ spin: 25 }, 300);
  await later(0.6);
  check(Math.abs(state.robot.roll + 90) < 0.5, '对位第一段只开放平移：转手机，机器人不翻滚', `roll=${state.robot.roll.toFixed(1)}`);
  await setPose({ forward: 18 }, 300);
  await expect((s) => s.view[1] < v0[1] - 0.1, '前倾 → 机器人向上平移（面板在画面里下移）', (s) => `view y ${v0[1].toFixed(2)} → ${s.view[1].toFixed(2)}`);

  // 闭环把面板推进对位框
  const tickBefore = vibCount('tick');
  for (let i = 0; i < 400 && !read().alignTranslated; i++) {
    const [vx, vy] = state.view;
    const k = 40;
    const len = Math.hypot(vx, vy);
    const scale = Math.min(1, 22 / Math.max(1e-6, len * k));
    await setPose({ right: vx * k * scale, forward: vy * k * scale }, 60);
  }
  await until((s) => s.alignTranslated, '面板进入对位框，平移吸附', 2000);
  check(vibCount('tick') > tickBefore, '对位吸附时手机 tick');
  await neutral(300);

  // 翻滚：机器人要顺时针转 90°
  await until((s) => !s.robot.moving, '平移吸附动画结束', 2000);
  await setPose({ spin: 14 }, 300);
  await shot('l4-02-roll');
  await neutral(200);
  const r0 = state.robot.roll;
  await setPose({ spin: 22 }, 300);
  await expect((s) => s.robot.roll > r0 + 5, '顺时针转手机 → 机器人顺时针翻滚', (s) => `roll ${r0.toFixed(0)} → ${s.robot.roll.toFixed(0)}`);
  for (let i = 0; i < 400 && read().step === 'Align'; i++) {
    const need = -state.robot.roll;
    await setPose({ spin: Math.max(-26, Math.min(26, need * 0.6 + Math.sign(need) * 6)) }, 60);
  }
  await until((s) => s.step === 'ArmCalibrate', '翻滚对正后进入机械臂接入', 3000);
  check(Math.abs(state.robot.roll) < 1 && Math.hypot(state.robot.x, state.robot.y) < 0.01, '对位完成，机器人吸附到工作位置');
  await neutral(300);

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
  // 机器人往右飞开后，最左边的旋钮超出机械臂可达半径：对得准，但抓不到
  await aim('Knob1');
  hand.grip = 1;
  await later(0.6);
  check(state.held === null && state.hovered === 'Knob1', '够不着的结构抓不到（先飞近）', `held=${state.held} 可达半径 ${state.reachLimit} m`);
  hand.grip = 0;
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
    await ramp(hand, { roll: -50 }, 600);
    await expect((s) => Math.abs(st(id).progress - 50) < 6, `${id} 跟着手转（轻结构直接跟手）`, (s) => `progress=${st(id).progress.toFixed(1)}`);
    check(Math.hypot(state.robot.x - k0.x, state.robot.y - k0.y) < 0.002 && Math.abs(state.robot.roll - k0.roll) < 0.2, `${id} 是轻结构，机器人不受影响`);
    if (id === 'Knob1') {
      // 抓着结构时机器人被撑住：倾斜手机只出尾焰，不会把机器人飞走
      await setPose({ right: 20 }, 200);
      await later(0.6);
      check(Math.hypot(state.robot.x - k0.x, state.robot.y - k0.y) < 0.002, '抓着结构时倾斜手机，机器人不动（被结构撑住）', `偏移 ${Math.hypot(state.robot.x - k0.x, state.robot.y - k0.y).toFixed(3)} m`);
      await neutral(150);
    }
    await release();
    await ramp(hand, { roll: 0 }, 400);
    await grab(id);
    await ramp(hand, { roll: -48 }, 600);
    await until((s) => st(id).done, `${id} 拧开`, 2000);
    hand.grip = 0;
    await ramp(hand, { roll: 0 }, 300);
  }
  await until((s) => s.step === 'Cover', '两颗旋钮都拧开，进入盖板', 2000);

  // 3 检修盖板（轻·滑动，往下拉 62cm）
  await grab('ServiceCover');
  const c0 = { ...state.robot };
  await ramp(hand, { ny: hand.ny + 0.62 / 1.7 + 0.03 }, 1200);
  await until((s) => st('ServiceCover').done, '盖板拉到底', 2000);
  check(Math.hypot(state.robot.x - c0.x, state.robot.y - c0.y) < 0.002, '盖板是轻结构，机器人不动');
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
  check(Math.hypot(state.robot.x - pushedAt.x, state.robot.y - pushedAt.y) < 0.005 && !state.robot.moving, '松手后不自动回正：机器人留在被推开的位置', `x=${state.robot.x.toFixed(3)}`);
  await flyHome('模块 4a');
  // 4b 推太远：超出机械臂可达范围，脱手
  const impactBefore = vibCount('impact');
  await grab('Module');
  const m1 = { ...state.robot };
  await ramp(hand, { nx: hand.nx - 0.34 }, 1600);
  await until((s) => s.held === null, '手推太远：机械臂伸到可达半径时脱手', 2500);
  check(vibCount('impact') > impactBefore, '脱手时手机 impact');
  const pushedM = Math.hypot(state.robot.x - m1.x, state.robot.y - m1.y);
  // 抓取点相对机器人的距离：手的 0–1 目标换回机器人画面坐标（x 跨 2.6 m、y 跨 1.7 m）
  const [tx, ty] = st('Module').target;
  const gripDist = Math.hypot((tx - 0.5) * 2.6, (0.5 - ty) * 1.7);
  check(pushedM > 0.6 && Math.abs(gripDist - state.reachLimit) < 0.08, '脱手时抓取点离机器人约一个可达半径（按机器人现在的位置算）', `抓取点距离 ${gripDist.toFixed(2)} m，机器人被推开 ${pushedM.toFixed(2)} m`);
  await later(0.6);
  check(Math.hypot(state.robot.x - m1.x, state.robot.y - m1.y) > 0.6, '脱手后同样不回正', `离抓住处 ${Math.hypot(state.robot.x - m1.x, state.robot.y - m1.y).toFixed(2)} m`);
  // 脱手后一直握着拳飞回来：对准模块也不能重新抓（要先张开、再握拳）
  await flyHome('模块 4b');
  const [mx, my] = st('Module').target;
  await ramp(hand, { nx: mx, ny: my }, 400);
  await later(1.0);
  check(state.held === null && state.hovered === 'Module', '握着拳对准也不会重新抓：要先张开、再握拳', `held=${state.held} hovered=${state.hovered}`);
  hand.grip = 0;
  // 4c 握住后手别动、手机往左倾：推进器带着机器人和模块一起往左走（手相对身子不动）
  const confirmBefore = vibCount('confirm');
  await grab('Module');
  const m2 = { ...state.robot };
  const reach2 = state.armReach;
  await setPose({ right: -20 }, 300);
  await expect((s) => st('Module').progress > 0.08 && Math.abs(m2.x - s.robot.x - st('Module').progress) < 0.02, '推进器带着走：模块和机器人一起往左，走的距离一样', (s) => `module=${st('Module').progress.toFixed(3)} 机器人左移=${(m2.x - s.robot.x).toFixed(3)}`);
  check(Math.abs(state.armReach - reach2) < 0.01, '手不动时机械臂伸出的长度不变（手相对身子不动）', `${reach2.toFixed(3)} → ${state.armReach.toFixed(3)} m`);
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
  await flyHome('挡板 5a');
  // 5b 手机跟着导轨的方向转（前倾 → 左倾），一路顶过回弹力推到头，保持到锁扣扣上
  await grab('ElasticBaffle');
  const travelB = st('ElasticBaffle').travel;
  for (let i = 0; i < 160 && st('ElasticBaffle').progress < travelB - 0.02; i++) await steer('ElasticBaffle', true, 1, 24);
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
  await expect((s) => s.robot.roll > ring0.roll + 20 && st('LockRing').progress < 2, '手腕拧不动锁定环：锁定环不转，机器人反而顺时针翻滚', (s) => `翻滚 ${(s.robot.roll - ring0.roll).toFixed(1)}° ring=${st('LockRing').progress.toFixed(1)}`);
  await shot('l4-07-rolled');
  await ramp(hand, { roll: -45 }, 500);
  await expect((s) => s.held === 'LockRing' && s.robot.roll > ring0.roll + 40, '翻滚不设上限：拧过 30° 还抓着，不会脱手', (s) => `held=${s.held} 翻滚 ${(s.robot.roll - ring0.roll).toFixed(1)}°`);
  check(vibCount('warn') === warnBefore && vibCount('impact') === impact2, '没有翻滚告警和脱手震动');
  await release();
  const rolledAt = state.robot.roll;
  await ramp(hand, { roll: 0 }, 300);
  await later(0.6);
  check(Math.abs(state.robot.roll - rolledAt) < 0.5 && state.robot.roll > ring0.roll + 40, '松手后不自动转正：机器人保持被拧歪的姿态', `roll=${state.robot.roll.toFixed(1)}°`);
  await flyHome('锁定环 6a');
  // 6b 握住后手别动、逆时针转手机：机器人带着锁定环一起翻滚，转满一圈正好回到正立
  await grab('LockRing');
  const ring1 = { ...state.robot };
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
  const lat = state.lateral;
  check(lat[0] < -0.9, '卡口在重心正下方：逆时针拧时平移补偿朝左', `lateral=(${lat.map((v) => v.toFixed(2))})`);
  // 7a 手腕自己拧卡口：卡口不转，机器人被反推着绕卡口转（往右漂、顺时针翻）
  await grab('BayonetCollar');
  const a0 = { ...state.robot };
  await ramp(hand, { roll: -25 }, 600);
  await expect((s) => st('BayonetCollar').progress < 1 && s.robot.x > a0.x + 0.12 && s.robot.roll > a0.roll + 15, '手腕拧不动卡口：机器人被反推着绕卡口转（往右漂、顺时针翻）', (s) => `collar=${st('BayonetCollar').progress.toFixed(1)} 右漂=${(s.robot.x - a0.x).toFixed(3)} 翻滚=${(s.robot.roll - a0.roll).toFixed(1)}`);
  await shot('l4-08-lateral');
  await release();
  await ramp(hand, { roll: 0 }, 300);
  await flyHome('天线 7a');
  // 7b 握住后只转手机、不倾斜：卡口在重心下方，光翻滚绕不过去，卡口不转、机器人不动
  await grab('BayonetCollar');
  const a1 = { ...state.robot };
  const reachA = state.armReach;
  await setPose({ spin: -22 }, 300);
  await later(0.8);
  check(st('BayonetCollar').progress < 1 && Math.abs(state.robot.roll - a1.roll) < 1 && Math.hypot(state.robot.x - a1.x, state.robot.y - a1.y) < 0.01, '只转手机不倾斜：光翻滚绕不过卡口，卡口不转、机器人不动', `collar=${st('BayonetCollar').progress.toFixed(1)}`);
  // 7c 再往左倾：翻滚 + 平移一起推，机器人带着卡口绕转轴转，转满 60° 锁死
  await setPose({ spin: -22, right: -20 }, 300);
  await expect((s) => st('BayonetCollar').progress > 15 && s.robot.x < a1.x - 0.05 && Math.abs(s.armReach - reachA) < 0.02, '翻滚 + 平移一起推：机器人带着卡口绕转轴转，机械臂伸出的长度不变', (s) => `collar=${st('BayonetCollar').progress.toFixed(1)} 左移=${(a1.x - s.robot.x).toFixed(3)}`, 4000);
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
