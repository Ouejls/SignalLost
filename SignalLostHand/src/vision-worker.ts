/// <reference lib="webworker" />
import { FilesetResolver, HandLandmarker } from '@mediapipe/tasks-vision';
const scope = self as unknown as DedicatedWorkerGlobalScope;
let detector: HandLandmarker | null = null;
scope.onmessage = async event => {
  const message = event.data;
  try {
    if (message.type === 'init') {
      const files = await FilesetResolver.forVisionTasks(message.base + 'wasm');
      detector = await HandLandmarker.createFromOptions(files, {
        baseOptions: { modelAssetPath: message.base + 'models/hand_landmarker.task', delegate: message.delegate },
        runningMode: 'VIDEO', numHands: 2,
        minHandDetectionConfidence: .55, minHandPresenceConfidence: .55, minTrackingConfidence: .5,
      });
      scope.postMessage({ type: 'ready' });
    } else if (message.type === 'frame') {
      const bitmap = message.bitmap as ImageBitmap;
      try {
        if (!detector) return;
        const result = detector.detectForVideo(bitmap, message.timestamp);
        scope.postMessage({ type: 'result', landmarks: result.landmarks });
      } finally { bitmap.close(); }
    }
  } catch (error) {
    scope.postMessage({ type: 'error', message: String(error) });
  }
};
