/// <reference lib="webworker" />
import { FilesetResolver, HandLandmarker } from '@mediapipe/tasks-vision';
const scope = self as unknown as DedicatedWorkerGlobalScope;
let detector: HandLandmarker | null = null;
scope.onmessage = async event => {
  const message = event.data;
  try {
    if (message.type === 'init') {
      // This is a module worker, so use MediaPipe's ES-module wasm loader; it registers ModuleFactory on globalThis.
      const files = await FilesetResolver.forVisionTasks(message.base + 'wasm', true);
      detector = await HandLandmarker.createFromOptions(files, {
        baseOptions: { modelAssetPath: message.base + 'models/hand_landmarker.task', delegate: message.delegate },
        runningMode: 'VIDEO', numHands: message.numHands,
        minHandDetectionConfidence: .55, minHandPresenceConfidence: .55, minTrackingConfidence: .5,
      });
      scope.postMessage({ type: 'ready' });
    } else if (message.type === 'frame') {
      const bitmap = message.bitmap as ImageBitmap;
      try {
        if (!detector) return;
        const result = detector.detectForVideo(bitmap, message.timestamp);
        // Top handedness label per hand, index-aligned with landmarks.
        scope.postMessage({ type: 'result', landmarks: result.landmarks, handedness: result.handedness.map(c => c[0]?.categoryName ?? '') });
      } finally { bitmap.close(); }
    }
  } catch (error) {
    scope.postMessage({ type: 'error', message: String(error) });
  }
};
