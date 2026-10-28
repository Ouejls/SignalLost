// mock-pc：模拟 Unity 端的 WebSocket 服务器。默认是元件测试台，--opening 跑「开场来电」流程。用法见 README.md

import { randomInt } from 'node:crypto';

import qrcode from 'qrcode-terminal';
import { WebSocketServer } from 'ws';

import { lanAddresses } from './lan';
import { info, warn } from './netlog';
import {
  CONNECT_URL_PREFIX,
  DEFAULT_PORT,
  PROTO_VERSION,
  WS_PATH,
  type ErrorCode,
  type PhoneMessage,
  type WelcomeData,
} from './protocol';
import { OpeningScript } from './script';
import { Session, type SessionEvents } from './session';
import { TestBench } from './test-bench';

// 去掉容易看错的 0 O 1 I
const CODE_CHARS = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
const EMULATOR_HOST = '10.0.2.2';

interface Options {
  code?: string;
  host?: string;
  opening?: boolean;
}

/** 剧本：游戏状态放在这里而不是连接里，终端重连后按当前状态重发界面 */
interface Script {
  welcome(): WelcomeData;
  attach(session: Session): void;
  detach(session: Session): void;
  handle(msg: PhoneMessage): void;
}

function usage(): string {
  return [
    '用法：npm start -- [--code K7QX] [--host 192.168.1.23] [--opening]',
    '  --code     固定 4 位配对码（默认每次启动随机生成）',
    '  --host     二维码里使用的 IP（默认自动选择局域网 IPv4，优先 Wi‑Fi / 热点网卡）',
    '  --opening  跑「开场来电」流程（默认是元件测试台）',
  ].join('\n');
}

function parseArgs(argv: string[]): Options {
  const options: Options = {};
  for (let i = 0; i < argv.length; i++) {
    const [flag, inline] = argv[i].split('=', 2);
    const value = (): string => {
      const v = inline ?? argv[++i];
      if (v === undefined) fail(`${flag} 缺少参数值`);
      return v;
    };
    if (flag === '--code') options.code = value();
    else if (flag === '--host') options.host = value();
    else if (flag === '--opening') options.opening = true;
    else if (flag === '--help' || flag === '-h') {
      console.log(usage());
      process.exit(0);
    } else warn(`未知参数 ${argv[i]}，已忽略`);
  }
  return options;
}

function fail(message: string): never {
  console.error(`[PC] ${message}\n${usage()}`);
  process.exit(1);
}

function pairingCode(fixed: string | undefined): string {
  if (fixed !== undefined) {
    if (!/^[A-Za-z0-9]{4}$/.test(fixed)) fail(`配对码必须是 4 位字母或数字：${fixed}`);
    return fixed.toUpperCase();
  }
  return Array.from({ length: 4 }, () => CODE_CHARS[randomInt(CODE_CHARS.length)]).join('');
}

const options = parseArgs(process.argv.slice(2));
const code = pairingCode(options.code);
const script: Script = options.opening ? new OpeningScript() : new TestBench();
let active: Session | null = null;
let nextId = 0;

function reject(session: Session, errorCode: ErrorCode, msg: string): void {
  warn(`#${session.id} 握手失败（${errorCode}）：${msg}`);
  session.send('error', { code: errorCode, msg });
  session.close(1008, errorCode);
}

const events: SessionEvents = {
  hello(session, d) {
    if (d.proto !== PROTO_VERSION) {
      reject(session, 'badProto', `协议版本不兼容：PC 为 ${PROTO_VERSION}，终端为 ${String(d.proto)}`);
      return;
    }
    if (d.code !== code) {
      reject(session, 'badCode', '配对码错误');
      return;
    }
    // 单连接：新连接握手成功后顶替旧连接
    if (active && active !== session) {
      info(`#${active.id} 被 #${session.id} 顶替`);
      active.send('error', { code: 'replaced', msg: '已被新的终端连接顶替' });
      active.close(1000, 'replaced');
    }
    active = session;
    session.ready = true;
    const device = d.device;
    info(
      `#${session.id} 握手成功：${device?.model ?? '?'} / ${device?.os ?? '?'}，` +
        `amplitude=${String(device?.amplitude)}，屏幕 ${d.screen?.w ?? '?'}×${d.screen?.h ?? '?'}`,
    );
    session.send('welcome', script.welcome());
    script.attach(session);
  },
  message(session, msg) {
    if (session === active) script.handle(msg);
  },
  closed(session) {
    info(`#${session.id} 连接关闭`);
    if (session === active) {
      active = null;
      script.detach(session);
    }
  },
};

function printBanner(): void {
  const candidates = lanAddresses();
  const host = options.host ?? candidates[0]?.address;
  console.log(`\nSignal Lost mock-pc · 协议 v${PROTO_VERSION}`);
  console.log(`剧本：${options.opening ? '开场来电' : '元件测试台（--opening 切换到开场来电）'}`);
  console.log(`WebSocket 服务已启动：ws://0.0.0.0:${DEFAULT_PORT}${WS_PATH}\n`);
  if (host) {
    const url = `${CONNECT_URL_PREFIX}?host=${host}&port=${DEFAULT_PORT}&code=${code}`;
    qrcode.generate(url, { small: true }, (qr) => console.log(qr));
    console.log(url);
  } else {
    warn('没有找到局域网 IPv4，真机无法连接（模拟器仍可连接 10.0.2.2）');
  }
  console.log(`\n  IP      ${host ?? '（无）'}`);
  console.log(`  端口    ${DEFAULT_PORT}`);
  console.log(`  配对码  ${code}\n`);
  const others = candidates.filter((c) => c.address !== host);
  if (others.length > 0) {
    console.log(`  其他网卡：${others.map((c) => `${c.address}（${c.name}）`).join('，')}`);
  }
  if (options.host && !candidates.some((c) => c.address === options.host)) {
    warn(`--host ${options.host} 不是本机网卡上的地址`);
  }
  console.log(`  模拟器请连接 ${EMULATOR_HOST}（Android 模拟器访问本机用的地址），配对码同上\n`);
}

const wss = new WebSocketServer({ port: DEFAULT_PORT, path: WS_PATH });

wss.on('listening', printBanner);
wss.on('error', (err: NodeJS.ErrnoException) => {
  if (err.code === 'EADDRINUSE') fail(`端口 ${DEFAULT_PORT} 已被占用（是不是已经开着一个 mock-pc？）`);
  fail(`服务器出错：${err.message}`);
});
wss.on('connection', (ws, req) => {
  const session = new Session(++nextId, ws, events);
  info(`#${session.id} 新连接：${req.socket.remoteAddress ?? '?'}`);
});

process.on('SIGINT', () => {
  info('退出');
  for (const client of wss.clients) client.close(1001, 'shutdown');
  wss.close();
  setTimeout(() => process.exit(0), 200);
});
