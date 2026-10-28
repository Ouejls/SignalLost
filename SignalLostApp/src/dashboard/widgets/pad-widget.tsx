import { Fragment, memo, useEffect, useRef, useState } from 'react';
import { View, type GestureResponderEvent, type LayoutChangeEvent } from 'react-native';

import type { PadWidget as PadDef } from '../../net/protocol';
import { touchDown, touchMove, touchUp } from '../../net/touch-sender';
import { colors } from '../../theme';
import { lockScroll } from '../scroll-lock';
import { Frame } from './frame';

type Point = { x: number; y: number };
type Phase = 'down' | 'move' | 'up';

/** 四分格线，中线深一点 */
const GRID = [0.25, 0.5, 0.75];

/** 触摸板：区域内按下才发 touch，坐标相对这块区域（0–1，移出后限制在边上）；本地画出手指位置 */
export const PadWidget = memo(function PadWidget({ def }: { def: PadDef }) {
  const enabled = def.enabled !== false;
  const size = useRef({ width: 1, height: 1 });
  // 手指 id → 当前位置；用 ref 判断是不是这块区域里按下的手指，state 只用来重画
  const active = useRef(new Map<number, Point>());
  const unlockScroll = useRef<(() => void) | null>(null);
  const [points, setPoints] = useState<[number, Point][]>([]);

  const sync = () => {
    setPoints([...active.current]);
    if (active.current.size > 0) unlockScroll.current ??= lockScroll();
    else {
      unlockScroll.current?.();
      unlockScroll.current = null;
    }
  };

  // 被禁用或移除时，还按着的手指补发抬起
  const releaseAll = () => {
    for (const [id, p] of active.current) touchUp(id, p.x, p.y);
    active.current.clear();
    sync();
  };
  useEffect(() => {
    if (!enabled) releaseAll();
  }, [enabled]);
  useEffect(() => () => releaseAll(), []);

  const onLayout = (e: LayoutChangeEvent) => {
    const { width, height } = e.nativeEvent.layout;
    size.current = { width: Math.max(1, width), height: Math.max(1, height) };
  };

  // 子元素都不接收触摸，所以 locationX / Y 一定相对这块区域
  const handle = (e: GestureResponderEvent, phase: Phase) => {
    if (!enabled) return;
    for (const t of e.nativeEvent.changedTouches) {
      const id = Number(t.identifier);
      const p = {
        x: Math.min(1, Math.max(0, t.locationX / size.current.width)),
        y: Math.min(1, Math.max(0, t.locationY / size.current.height)),
      };
      if (phase === 'down') {
        active.current.set(id, p);
        touchDown(id, p.x, p.y);
      } else if (active.current.has(id)) {
        if (phase === 'move') {
          active.current.set(id, p);
          touchMove(id, p.x, p.y);
        } else {
          active.current.delete(id);
          touchUp(id, p.x, p.y);
        }
      }
    }
    sync();
  };

  return (
    <Frame label={def.label} code={def.id} disabled={!enabled}>
      <View
        onLayout={onLayout}
        onStartShouldSetResponder={() => enabled}
        onMoveShouldSetResponder={() => enabled}
        onResponderTerminationRequest={() => false}
        onTouchStart={(e) => handle(e, 'down')}
        onTouchMove={(e) => handle(e, 'move')}
        onTouchEnd={(e) => handle(e, 'up')}
        onTouchCancel={(e) => handle(e, 'up')}
        style={{
          // 占几列就是几比一，免得横屏下把一屏的高度都占满
          aspectRatio: Math.max(1, def.span ?? 1),
          borderWidth: 1,
          borderRadius: 2,
          borderColor: points.length > 0 ? colors.accent : colors.border,
          backgroundColor: colors.accentSoft,
          overflow: 'hidden',
        }}
      >
        <View style={{ position: 'absolute', top: 0, left: 0, right: 0, bottom: 0, pointerEvents: 'none' }}>
          {GRID.map((g) => (
            <Fragment key={g}>
              <View
                style={{
                  position: 'absolute',
                  left: `${g * 100}%`,
                  top: 0,
                  bottom: 0,
                  width: 1,
                  backgroundColor: g === 0.5 ? colors.border : colors.faint,
                }}
              />
              <View
                style={{
                  position: 'absolute',
                  top: `${g * 100}%`,
                  left: 0,
                  right: 0,
                  height: 1,
                  backgroundColor: g === 0.5 ? colors.border : colors.faint,
                }}
              />
            </Fragment>
          ))}
          {points.map(([id, p]) => (
            <View
              key={id}
              style={{
                position: 'absolute',
                left: `${p.x * 100}%`,
                top: `${p.y * 100}%`,
                width: 36,
                height: 36,
                marginLeft: -18,
                marginTop: -18,
                borderRadius: 18,
                borderWidth: 2,
                borderColor: colors.accent,
                boxShadow: `0 0 0 6px ${colors.accentPressed}`,
              }}
            />
          ))}
        </View>
      </View>
    </Frame>
  );
});
