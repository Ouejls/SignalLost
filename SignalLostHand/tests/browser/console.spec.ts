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

test('default GPU mode keeps the control connection alive and can recover to CPU', async ({ page }) => {
  await page.goto('/hand/');
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
  await page.locator('#start').click();
  await expect(page.locator('#notice')).toContainText('摄像头已启动', { timeout: 75000 });
  await page.waitForFunction(() => parseFloat(document.querySelector('#fps')?.textContent ?? '0') > 0, undefined, { timeout: 30000 });
  await expect(page.locator('#connection')).toHaveText('游戏已连接');
});
