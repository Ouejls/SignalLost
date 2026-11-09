import { test, expect } from '@playwright/test';

test('mouse console sends documented geometry and does not select a player hand', async ({ page }) => {
  await page.addInitScript(() => {
    const original = window.WebSocket;
    (window as any).__wire = [];
    (window as any).WebSocket = class extends original {
      send(data: string | Blob | BufferSource) {
        if (typeof data === 'string') { const packets = (window as any).__wire; packets.push(JSON.parse(data)); if (packets.length > 300) packets.shift(); }
        super.send(data);
      }
    };
  });
  await page.goto('/hand/?sim=mouse');
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
  await page.waitForFunction(() => (window as any).__wire.some((p: any) => p.t === 'hello' && p.d.client === 'hand'));
  const box = await page.locator('#viewport').boundingBox();
  if (!box) throw new Error('Simulation viewport is missing');
  await page.mouse.move(box.x + box.width * .5, box.y + box.height * .5);
  await page.mouse.down();
  await page.waitForFunction(() => (window as any).__wire.some((p: any) => p.t === 'hand' && p.d.hands.some((h: any) => h.pinch === 1)));
  await page.mouse.wheel(0, -120);
  await page.waitForFunction(() => (window as any).__wire.some((p: any) => p.t === 'hand' && p.d.hands.some((h: any) => h.roll < -.1)));
  await page.keyboard.down('Shift');
  await page.waitForFunction(() => (window as any).__wire.some((p: any) => p.t === 'hand' && p.d.hands.length === 2));
  await page.keyboard.up('Shift');
  await page.mouse.up();
  await page.mouse.move(2, 2);
  await page.waitForFunction(() => (window as any).__wire.at(-1)?.t === 'hand' && (window as any).__wire.at(-1).d.hands.length === 0);
  await page.screenshot({ path: 'test-results/hand-console-simulation.png', fullPage: true });
});

test('camera mode loads the local model and processes a fake video feed', async ({ page }) => {
  await page.addInitScript(() => {
    const original = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
    navigator.mediaDevices.getUserMedia = constraints => original({ ...constraints, video: { width: { exact: 640 }, height: { exact: 480 }, frameRate: { ideal: 30 } } });
  });
  const external: string[] = [];
  page.on('request', r => { if (r.url().startsWith('http') && !r.url().startsWith('http://localhost:8765/')) external.push(r.url()); });
  await page.goto('/hand/?delegate=cpu');
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
  await page.locator('#start').click();
  await expect(page.locator('#notice')).toContainText('摄像头已启动', { timeout: 75000 });
  await page.waitForFunction(() => parseFloat(document.querySelector('#fps')?.textContent ?? '0') > 0, undefined, { timeout: 20000 });
  const videoSize = await page.locator('video').evaluate(v => ({ width:(v as HTMLVideoElement).videoWidth,height:(v as HTMLVideoElement).videoHeight }));
  expect(videoSize).toEqual({width:640,height:480});
  const frame = await page.locator('#viewport').boundingBox();
  expect(frame!.width/frame!.height).toBeCloseTo(4/3,2);
  expect(external).toEqual([]);
  await page.screenshot({ path: 'test-results/hand-console-camera-smoke.png', fullPage: true });
});

test('camera mode sends only the largest right hand; ?pick=all restores sending every hand', async ({ page }) => {
  await page.addInitScript(() => {
    const w = window as any;
    const original = window.WebSocket;
    w.__wire = []; w.__init = [];
    w.WebSocket = class extends original {
      send(data: string | Blob | BufferSource) {
        if (typeof data === 'string') { w.__wire.push(JSON.parse(data)); if (w.__wire.length > 300) w.__wire.shift(); }
        super.send(data);
      }
    };
    // Stands in for MediaPipe: a bystander's small right hand, the player's larger left hand, then the player's right hand.
    const shape: Record<number, number[]> = { 0:[0,0], 5:[-.32,-.95], 9:[0,-1], 13:[.24,-.93], 17:[.45,-.82], 4:[-.85,-.55], 8:[-.4,-1.75], 12:[0,-1.85], 16:[.3,-1.75], 20:[.55,-1.45] };
    const hand = (x: number, y: number, palm: number) => Array.from({ length: 21 }, (_, i) => { const [u, v] = shape[i] ?? shape[0]; return { x: x + u * palm * .6, y: y + v * palm, z: 0 }; });
    const detections = [{ points: hand(.85, .3, .06), label: 'Right' }, { points: hand(.25, .75, .22), label: 'Left' }, { points: hand(.62, .72, .15), label: 'Right' }];
    w.Worker = class {
      onmessage: ((event: { data: unknown }) => void) | null = null;
      onerror: ((event: unknown) => void) | null = null;
      numHands = 0;
      postMessage(message: any) {
        if (message.type === 'init') { w.__init.push(message); this.numHands = message.numHands; setTimeout(() => this.onmessage?.({ data: { type: 'ready' } })); }
        else if (message.type === 'frame') {
          message.bitmap.close();
          const found = detections.slice(0, this.numHands); // MediaPipe returns at most numHands hands
          setTimeout(() => this.onmessage?.({ data: { type: 'result', landmarks: found.map(d => d.points), handedness: found.map(d => d.label) } }), 5);
        }
      }
      terminate() {}
    };
  });
  const run = async (url: string) => {
    await page.goto(url);
    await expect(page.locator('#connection')).toHaveText('游戏已连接');
    await page.locator('#start').click();
    await expect(page.locator('#notice')).toContainText('摄像头已启动');
    await page.waitForFunction(() => (window as any).__wire.filter((p: any) => p.t === 'hand' && p.d.hands.length).length >= 10);
    return page.evaluate(() => ({
      numHands: (window as any).__init.map((m: any) => m.numHands) as number[],
      sent: (window as any).__wire.filter((p: any) => p.t === 'hand' && p.d.hands.length).map((p: any) => p.d.hands.map((h: any) => h.x)) as number[][],
    }));
  };
  const playerX = 1 - .62; // mirrored palm centre of the player's right hand

  const right = await run('/hand/');
  expect(right.numHands).toEqual([4]);
  for (const xs of right.sent) { expect(xs).toHaveLength(1); expect(Math.abs(xs[0] - playerX)).toBeLessThan(.05); }
  await expect(page.locator('#mode')).toHaveText('摄像头输入 · 只认最大的右手');
  await expect(page.locator('#hands')).toHaveText('跟踪最大的右手 · 画面中 3 只手');
  await expect(page.locator('#notice')).toContainText('举起右手');
  await page.screenshot({ path: 'test-results/hand-console-largest-right.png', fullPage: true });

  // The original output: two MediaPipe slots, both taken here by hands that are not the player's right hand.
  const all = await run('/hand/?pick=all');
  expect(all.numHands).toEqual([2]);
  for (const xs of all.sent) { expect(xs).toHaveLength(2); expect(xs.every(x => Math.abs(x - playerX) > .1)).toBe(true); }
  await expect(page.locator('#hands')).toHaveText('检测到 2 只手');
});

test('default GPU mode keeps the control connection alive and can recover to CPU', async ({ page }) => {
  await page.goto('/hand/');
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
  await page.locator('#start').click();
  await expect(page.locator('#notice')).toContainText('摄像头已启动', { timeout: 75000 });
  await page.waitForFunction(() => parseFloat(document.querySelector('#fps')?.textContent ?? '0') > 0, undefined, { timeout: 30000 });
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
});
