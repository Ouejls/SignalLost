import { PROTO_VERSION, parsePacket, type CameraInfo, type HandConfig, type HandGeometry } from './protocol.ts';

export class HandConnection {
  config: HandConfig = { handHz: 30, mirror: true, debug: true };
  camera: CameraInfo = { w: 1280, h: 720, fps: 30 };
  online = false;
  onStatus = (_text: string, _online: boolean) => {};
  onConfig = (_config: HandConfig) => {};
  onLatency = (_ms: number) => {};
  private socket: WebSocket | null = null;
  private sequence = 0;
  private lastReceived = 0;
  private attempt = 0;
  private generation = 0;
  private stopped = false;
  private retry: ReturnType<typeof setTimeout> | null = null;
  private heartbeat: ReturnType<typeof setInterval> | null = null;

  constructor(private readonly url: string) {}
  connect(): void {
    this.stopped = false;
    const generation = ++this.generation;
    this.cleanup();
    this.online = false;
    this.sequence = 0;
    this.onStatus('连接游戏中…', false);
    const socket = this.socket = new WebSocket(this.url);
    socket.onopen = () => {
      if (generation !== this.generation) return;
      this.lastReceived = Date.now();
      this.send('hello', { proto: PROTO_VERSION, client: 'hand', camera: this.camera });
      this.heartbeat = setInterval(() => {
        if (Date.now() - this.lastReceived > 6000) { socket.close(); return; }
        if (this.online) this.send('ping', { t: Date.now() });
      }, 2000);
    };
    socket.onmessage = event => {
      if (generation !== this.generation || typeof event.data !== 'string') return;
      const message = parsePacket(event.data);
      if (!message) { console.warn('[NET] 忽略无效消息'); return; }
      this.lastReceived = Date.now();
      if (message.t === 'welcome') {
        if (message.d.proto !== PROTO_VERSION) { this.stopped = true; socket.close(); this.onStatus('协议版本不一致，请重新打开控制台', false); return; }
        this.online = true; this.attempt = 0;
        this.configure(message.d);
        this.onStatus('游戏已连接', true);
      } else if (message.t === 'config') this.configure(message.d);
      else if (message.t === 'pong' && typeof message.d.t === 'number') this.onLatency(Math.max(0, Date.now() - message.d.t));
      else if (message.t === 'error') {
        this.stopped = true; this.online = false;
        this.onStatus(typeof message.d.msg === 'string' ? message.d.msg : '连接被拒绝', false);
        socket.close();
      }
    };
    socket.onclose = () => {
      if (generation !== this.generation) return;
      this.online = false;
      if (this.heartbeat) clearInterval(this.heartbeat);
      if (this.stopped) return;
      const delay = [500, 1000, 2000, 4000][this.attempt++] ?? 5000;
      this.onStatus('等待游戏 · 正在重连', false);
      this.retry = setTimeout(() => this.connect(), delay);
    };
    socket.onerror = () => socket.close();
  }
  private configure(d: Record<string, unknown>): void {
    if (typeof d.handHz === 'number' && Number.isFinite(d.handHz)) this.config.handHz = Math.max(0, Math.min(60, d.handHz));
    if (typeof d.mirror === 'boolean') this.config.mirror = d.mirror;
    if (typeof d.debug === 'boolean') this.config.debug = d.debug;
    this.onConfig(this.config);
  }
  sendHands(hands: HandGeometry[]): void { if (this.online) this.send('hand', { hands }); }
  private send(t: string, d: unknown): void {
    if (this.socket?.readyState === WebSocket.OPEN) this.socket.send(JSON.stringify({ t, s: ++this.sequence, d }));
  }
  private cleanup(): void {
    if (this.retry) clearTimeout(this.retry);
    if (this.heartbeat) clearInterval(this.heartbeat);
    this.retry = this.heartbeat = null;
    this.socket?.close();
  }
  stop(): void { this.stopped = true; this.generation++; this.cleanup(); this.online = false; }
}
