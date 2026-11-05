// Mirrors protocol/PROTOCOL.md, the /hand contract. No gameplay decisions belong here.
export const PROTO_VERSION = 1;
export interface HandGeometry { x: number; y: number; size: number; pinch: number; grip: number; roll: number }
export interface CameraInfo { w: number; h: number; fps: number }
export interface HandConfig { handHz: number; mirror: boolean; debug: boolean }
export interface Packet { t: string; s: number; d: Record<string, unknown> }
export function parsePacket(text: string): Packet | null {
  try {
    const v = JSON.parse(text);
    return v && typeof v.t === 'string' && Number.isSafeInteger(v.s) && v.s > 0 && v.d && typeof v.d === 'object' && !Array.isArray(v.d) ? v as Packet : null;
  } catch { return null; }
}
