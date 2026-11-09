import './style.css';
import { HandConnection } from './connection.ts';
import type { Landmark } from './geometry.ts';
import { NUM_HANDS, pickHands, type Candidate, type PickMode } from './pick.ts';
import type { HandGeometry } from './protocol.ts';

const get = <T extends HTMLElement>(id: string) => document.getElementById(id) as T;
const video = get<HTMLVideoElement>('video');
const canvas = get<HTMLCanvasElement>('canvas');
const ctx = canvas.getContext('2d')!;
const viewport = get<HTMLDivElement>('viewport');
const query = new URLSearchParams(location.search);
const sim = query.get('sim') === 'mouse';
// Default: only the largest right hand reaches Unity. ?pick=all restores sending every detected hand.
const pick: PickMode = query.get('pick') === 'all' ? 'all' : 'right';
const readyNotice = '摄像头已启动。' + (pick === 'right' ? '举起右手保持不动' : '保持一只手不动') + '，等待游戏内校准完成。';
const connection = new HandConnection(query.get('ws') ?? 'ws://localhost:8765/hand');
let worker: Worker | null = null;
let visionReady = false, inFlight = false, switchingDelegate = false;
let visionGeneration = 0, frameStarted = 0;
let delegate: 'GPU' | 'CPU' = query.get('delegate') === 'cpu' ? 'CPU' : 'GPU';
let stream: MediaStream | null = null;
let cameraRequested = false;
let retryAt = 0;
let opening = false;
let lastVideoTime = -1;
let lastProcess = -Infinity;
let lastEmptySend = -Infinity;
let previousHands = -1;
let fpsAt = performance.now(), frameCounter = 0;
let mouse = { x: .5, y: .5, down: false, roll: 0, spectator: false, inside: true };
const chains = [[0,1,2,3,4],[0,5,6,7,8],[5,9,10,11,12],[9,13,14,15,16],[13,17,18,19,20],[0,17]];

connection.onStatus = (text, online) => { get('connection').textContent = text; get('connection').classList.toggle('online', online); if (online) { lastEmptySend = -Infinity; previousHands = -1; } };
connection.onConfig = config => { video.style.transform = config.mirror ? 'scaleX(-1)' : ''; get('debug').hidden = !config.debug; };
connection.onLatency = ms => get('latency').textContent = '延迟 ' + ms + ' ms';
get('reconnect').onclick = () => connection.connect();
get('simulate').onclick = () => { const next = new URL(location.href); if (sim) next.searchParams.delete('sim'); else next.searchParams.set('sim','mouse'); location.assign(next); };
get('start').onclick = () => { cameraRequested = true; void openCamera(); };
get<HTMLSelectElement>('camera').onchange = () => { cameraRequested = true; void openCamera(); };

function initVision(selected: 'GPU' | 'CPU'): Promise<void> {
  worker?.terminate();
  const generation = ++visionGeneration;
  delegate = selected; visionReady = false; inFlight = false;
  // Module worker: the Vite dev server serves workers unbundled, and a classic worker cannot run their imports.
  worker = new Worker(new URL('./vision-worker.ts', import.meta.url), { type: 'module' });
  const current = worker;
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error('手部识别初始化超时')), 30000);
    current.onmessage = event => {
      if (generation !== visionGeneration) return;
      const message = event.data;
      if (message.type === 'ready') { clearTimeout(timeout); visionReady = true; resolve(); }
      else if (message.type === 'result') {
        inFlight = false;
        const labels = message.handedness as string[];
        const candidates = pickHands((message.landmarks as Landmark[][]).map((points, i) => ({ points, label: labels[i] ?? '' })), canvas.width, canvas.height, connection.config.mirror, pick);
        drawHands(candidates); deliver(candidates.filter(c => c.picked).map(c => c.geometry), performance.now(), candidates.length); frameCounter++;
      } else if (message.type === 'error') {
        inFlight = false;
        if (!visionReady) { clearTimeout(timeout); reject(new Error(message.message)); }
        else if (delegate === 'GPU') void fallbackCpu(message.message);
        else get('notice').textContent = '手部识别暂时异常，请重新启动摄像头。';
      }
    };
    current.onerror = event => { clearTimeout(timeout); reject(new Error(event.message)); };
    current.postMessage({ type: 'init', base: new URL(import.meta.env.BASE_URL, location.href).href, delegate: selected, numHands: NUM_HANDS[pick] });
  });
}
async function fallbackCpu(reason: string): Promise<void> {
  if (switchingDelegate || delegate === 'CPU') return;
  switchingDelegate = true;
  console.warn('[HAND] Switching to CPU worker:', reason);
  get('notice').textContent = '正在恢复手部识别…';
  try { await initVision('CPU'); get('notice').textContent = readyNotice; }
  catch(error) { get('notice').textContent = '手部识别启动失败：' + String(error); }
  finally { switchingDelegate = false; }
}

async function openCamera(): Promise<void> {
  if (opening || sim) return;
  opening = true;
  get<HTMLButtonElement>('start').disabled = true;
  try {
    stream?.getTracks().forEach(track => track.stop());
    const cameraId = get<HTMLSelectElement>('camera').value;
    stream = await navigator.mediaDevices.getUserMedia({ audio: false, video: { width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 30 }, ...(cameraId ? { deviceId: { exact: cameraId } } : {}) } });
    video.srcObject = stream;
    await video.play();
    canvas.width = video.videoWidth || 1280; canvas.height = video.videoHeight || 720;
    viewport.style.aspectRatio = canvas.width + ' / ' + canvas.height;
    const activeStream = stream;
    activeStream.getVideoTracks().forEach(track => track.addEventListener('ended', () => {
      if (stream !== activeStream) return;
      stream = null;
      get('notice').textContent = '摄像头连接中断，2 秒后重试。';
      retryAt = performance.now() + 2000;
      deliver([], performance.now());
    }));
    connection.camera = { w: canvas.width, h: canvas.height, fps: stream.getVideoTracks()[0].getSettings().frameRate ?? 30 };
    connection.connect();
    const devices = await navigator.mediaDevices.enumerateDevices();
    const select = get<HTMLSelectElement>('camera');
    const activeId = stream.getVideoTracks()[0].getSettings().deviceId;
    select.replaceChildren(...devices.filter(d=>d.kind==='videoinput').map((d,i) => { const o=document.createElement('option');o.value=d.deviceId;o.textContent=d.label || '摄像头 '+(i+1);o.selected=d.deviceId===activeId;return o; }));
    get('notice').textContent = '正在准备手部识别…';
    if (!visionReady) {
      try { await initVision(delegate); }
      catch(error) { if (delegate === 'CPU') throw error; await initVision('CPU'); }
    }
    video.style.display = 'block'; get('empty').style.display = 'none';
    get('notice').textContent = readyNotice;
    get('start').textContent = '重新启动摄像头';
    lastVideoTime = -1;
    retryAt = Infinity;
  } catch (error) {
    stream?.getTracks().forEach(track => track.stop()); stream = null;
    const e = error as DOMException;
    const reason = e.name === 'NotAllowedError' ? '摄像头未获授权，请允许此页面访问摄像头。' : e.name === 'NotReadableError' ? '摄像头被占用，请关闭其他视频程序。' : e.name === 'NotFoundError' ? '未找到摄像头，请连接 USB 摄像头。' : '摄像头或识别模型启动失败：' + e.message;
    get('notice').textContent = reason + ' 2 秒后重试。';
    retryAt = performance.now() + 2000;
  } finally { opening = false; get<HTMLButtonElement>('start').disabled = false; }
}
function deliver(hands: HandGeometry[], now: number, seen = hands.length): void {
  if (hands.length > 0 || previousHands !== 0 || now - lastEmptySend >= 200) {
    connection.sendHands(hands);
    if (!hands.length) lastEmptySend = now;
  }
  previousHands = hands.length;
  get('hands').textContent = sim || pick === 'all' ? (hands.length ? '检测到 ' + hands.length + ' 只手' : '未检测到手')
    : hands.length ? '跟踪最大的右手' + (seen > 1 ? ' · 画面中 ' + seen + ' 只手' : '') : seen ? '画面中 ' + seen + ' 只手，没有右手' : '未检测到手';
  if (connection.config.debug) get('debug').textContent = hands.map((h,i)=>'HAND '+(i+1)+'\nx '+h.x.toFixed(3)+'  y '+h.y.toFixed(3)+'  size '+h.size.toFixed(3)+'\npinch '+h.pinch.toFixed(2)+'  grip '+h.grip.toFixed(2)+'  roll '+h.roll.toFixed(2)).join('\n\n');
}
const sideNames = { right: '右手', left: '左手', unknown: '?' } as const;
function drawHands(candidates: readonly Candidate[]): void {
  ctx.clearRect(0,0,canvas.width,canvas.height);
  if (!connection.config.debug) return;
  const toPixel = (p: Landmark) => ({ x: (connection.config.mirror ? 1-p.x : p.x)*canvas.width, y:p.y*canvas.height });
  const font = Math.round(canvas.height/26);
  ctx.font = '600 '+font+'px "Microsoft YaHei UI","Microsoft YaHei",sans-serif';ctx.textAlign='center';
  let shown = 0;
  for (const hand of candidates) {
    // Hands sent to Unity keep the original colours; hands the right-hand filter drops are grey.
    const color=hand.picked?(shown++?'#e77d35':'#43bfc8'):'#9aa7a8';
    ctx.strokeStyle=color;ctx.fillStyle=color;ctx.lineWidth=hand.picked?3:2;
    for(const chain of chains){ctx.beginPath();chain.forEach((i,n)=>{const p=toPixel(hand.points[i]);if(n)ctx.lineTo(p.x,p.y);else ctx.moveTo(p.x,p.y);});ctx.stroke();}
    hand.points.forEach(raw=>{const p=toPixel(raw);ctx.beginPath();ctx.arc(p.x,p.y,hand.picked?4:3,0,Math.PI*2);ctx.fill();});
    // Side and palm span under the wrist, so on-site testers can check handedness and "largest".
    const label=sideNames[hand.side]+' '+hand.span.toFixed(2), wrist=toPixel(hand.points[0]), half=ctx.measureText(label).width/2+4;
    const x=Math.min(canvas.width-half,Math.max(half,wrist.x)), y=Math.min(canvas.height-font*.4,wrist.y+font*1.4);
    ctx.lineWidth=font/5;ctx.strokeStyle='#13262a';ctx.strokeText(label,x,y);ctx.fillText(label,x,y);
  }
}
function drawMouse(): HandGeometry[] {
  ctx.clearRect(0,0,canvas.width,canvas.height);
  ctx.strokeStyle='#38545b';ctx.lineWidth=1;
  for(let x=0;x<canvas.width;x+=64){ctx.beginPath();ctx.moveTo(x,0);ctx.lineTo(x,canvas.height);ctx.stroke();}
  for(let y=0;y<canvas.height;y+=64){ctx.beginPath();ctx.moveTo(0,y);ctx.lineTo(canvas.width,y);ctx.stroke();}
  if (!mouse.inside) return [];
  const hand: HandGeometry = { x:mouse.x,y:mouse.y,size:.20,pinch:mouse.down?1:0,grip:mouse.down?1:0,roll:mouse.roll };
  ctx.save();ctx.translate(mouse.x*canvas.width,mouse.y*canvas.height);ctx.rotate(mouse.roll);
  ctx.strokeStyle=mouse.down?'#e77d35':'#43bfc8';ctx.lineWidth=4;ctx.beginPath();ctx.arc(0,0,26,0,Math.PI*2);ctx.moveTo(0,0);ctx.lineTo(0,-70);ctx.stroke();ctx.restore();
  const hands=[hand];
  if(mouse.spectator) hands.push({x:.97,y:.06,size:.07,pinch:0,grip:0,roll:0});
  return Math.floor(performance.now()/800)%2===0 ? hands : hands.reverse();
}
viewport.addEventListener('pointermove',e=>{const r=viewport.getBoundingClientRect();mouse.x=Math.min(1,Math.max(0,(e.clientX-r.left)/r.width));mouse.y=Math.min(1,Math.max(0,(e.clientY-r.top)/r.height));mouse.inside=true;});
viewport.addEventListener('pointerdown',e=>{if(!sim||e.button!==0)return;mouse.down=true;viewport.setPointerCapture(e.pointerId);e.preventDefault();});
viewport.addEventListener('pointerup',()=>mouse.down=false);
viewport.addEventListener('pointerleave',()=>{if(!mouse.down)mouse.inside=false;});
viewport.addEventListener('wheel',e=>{if(!sim)return;e.preventDefault();mouse.roll += Math.sign(e.deltaY)*Math.PI/12;mouse.roll=Math.atan2(Math.sin(mouse.roll),Math.cos(mouse.roll));},{passive:false});
window.addEventListener('keydown',e=>{mouse.spectator=e.shiftKey;});
window.addEventListener('keyup',e=>{mouse.spectator=e.shiftKey;});
window.addEventListener('blur',()=>{mouse.down=false;mouse.spectator=false;});
window.addEventListener('pagehide',()=>{connection.stop();stream?.getTracks().forEach(t=>t.stop());worker?.terminate();});
if(sim){get('mode').textContent='鼠标模拟';get('empty').style.display='none';get('start').hidden=true;get('camera').hidden=true;get('simulate').textContent='切换到摄像头';get('notice').textContent='鼠标定位，按左键抓取，滚轮扭转。按住 Shift 添加旁观者手。';}
else get('mode').textContent='摄像头输入 · '+(pick==='right'?'只认最大的右手':'全部手');
connection.connect();
function tick(): void {
  const now=performance.now();
  if(cameraRequested&&!stream&&!opening&&now>=retryAt)void openCamera();
  const hz=connection.config.handHz;
  if(hz>0&&now-lastProcess>=1000/hz){
    if(sim){deliver(drawMouse(),now);frameCounter++;lastProcess=now;}
    else if(visionReady&&worker&&!inFlight&&stream&&video.readyState>=2&&video.currentTime!==lastVideoTime){
      lastVideoTime=video.currentTime;lastProcess=now;
      inFlight=true;frameStarted=now;
      const generation=visionGeneration;
      const width=Math.min(640,video.videoWidth),height=Math.round(width*video.videoHeight/video.videoWidth);
      void createImageBitmap(video,{resizeWidth:width,resizeHeight:height,resizeQuality:'low'}).then(bitmap=>{
        if(generation!==visionGeneration||!worker){bitmap.close();return;}
        worker.postMessage({type:'frame',bitmap,timestamp:now},[bitmap]);
      }).catch(()=>{inFlight=false;deliver([],performance.now());});
    } else if(!stream&&now-lastEmptySend>=200){deliver([],now);lastProcess=now;}
  }
  if(inFlight&&delegate==='GPU'&&now-frameStarted>1500)void fallbackCpu('inference exceeded 1500ms');
  if(now-fpsAt>=1000){get('fps').textContent=(frameCounter*1000/(now-fpsAt)).toFixed(1)+' FPS';frameCounter=0;fpsAt=now;}
  setTimeout(tick,8);
}
tick();
