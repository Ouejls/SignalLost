// 仪表盘状态：screen 整屏替换，set 更新值 / 打补丁 / 给 log 追加行。
// 放在组件外面：welcome 之后 screen 往往紧接着到，这时仪表盘组件可能还没挂载。

import { connection } from '../net/connection';
import { acceptScreenLanguage } from '../ui/phone-language';
import { isRecord, warnNet, warnOnce } from '../net/net-log';
import type { LogWidget, ScreenData, SetData, Theme, Widget, WidgetType } from '../net/protocol';

const DEFAULT_LOG_LINES = 6;
const THEMES: readonly Theme[] = ['normal', 'alert', 'dark'];

const COMMON_FIELDS = ['id', 'type', 'label', 'span', 'value', 'enabled'];
const TYPE_FIELDS: Record<WidgetType, readonly string[]> = {
  gauge: ['min', 'max', 'unit', 'warn', 'crit'],
  bar: ['min', 'max', 'unit', 'warn', 'crit'],
  wave: ['min', 'max'],
  led: [],
  text: ['mono'],
  log: ['lines'],
  button: ['hold'],
  switch: [],
  slider: ['steps'],
  knob: ['steps'],
  pad: [],
};

export interface DashboardState {
  screen: { id: string; theme: Theme; touch: boolean } | null;
  order: string[];
  widgets: Record<string, Widget>;
  /** log 控件的行，最新的在最后 */
  logs: Record<string, string[]>;
}

const EMPTY: DashboardState = { screen: null, order: [], widgets: {}, logs: {} };

let state = EMPTY;
const listeners = new Set<() => void>();

export function getDashboard(): DashboardState {
  return state;
}

export function subscribeDashboard(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

function commit(next: DashboardState): void {
  if (next === state) return;
  state = next;
  for (const listener of listeners) listener();
}

function splitLines(value: unknown): string[] {
  if (value === undefined || value === null || value === '') return [];
  return String(value).split('\n');
}

function keepLast(lines: string[], def: LogWidget): string[] {
  const n = typeof def.lines === 'number' && def.lines > 0 ? Math.floor(def.lines) : DEFAULT_LOG_LINES;
  return lines.slice(-n);
}

/** set 的值和控件类型对不上时警告并忽略 */
function acceptsValue(def: Widget, value: unknown): boolean {
  switch (def.type) {
    case 'gauge':
    case 'bar':
    case 'wave':
    case 'slider':
    case 'knob':
      return typeof value === 'number' && Number.isFinite(value);
    case 'switch':
      return typeof value === 'boolean';
    case 'led':
      return value === 'off' || value === 'ok' || value === 'warn' || value === 'crit' || value === 'blink';
    case 'text':
    case 'log':
      return typeof value === 'string' || typeof value === 'number';
    case 'button':
    case 'pad':
      return false;
  }
}

function checkFields(w: Record<string, unknown>, type: WidgetType): void {
  const known = TYPE_FIELDS[type];
  for (const key of Object.keys(w)) {
    if (!COMMON_FIELDS.includes(key) && !known.includes(key)) {
      warnOnce(`widget.${type}.${key}`, `${type} 控件带有未知字段 ${key}，已忽略`);
    }
  }
}

function applyScreen(d: ScreenData): DashboardState {
  const theme = THEMES.includes(d.theme) ? d.theme : 'normal';
  if (theme !== d.theme) warnNet(`未知的 theme "${String(d.theme)}"，按 normal 显示`);
  if (theme === 'alert' || theme === 'dark') warnOnce(`theme.${theme}`, `theme ${theme} 暂未实现，按 normal 显示`);
  if (d.touch === true) warnOnce('screen.touch', 'screen.touch（全屏触摸区）暂未实现');
  const next: DashboardState = {
    screen: { id: String(d.id), theme, touch: d.touch === true },
    order: [],
    widgets: {},
    logs: {},
  };
  // 一屏最多一个触摸区：全屏触摸区和 pad 控件二选一
  let hasTouchArea = d.touch === true;
  for (const w of Array.isArray(d.widgets) ? (d.widgets as unknown[]) : []) {
    if (!isRecord(w) || typeof w.id !== 'string' || typeof w.type !== 'string') {
      warnNet('控件缺少 id 或 type，已忽略');
      continue;
    }
    if (!(w.type in TYPE_FIELDS)) {
      warnNet(`未知的控件类型 "${w.type}"（${w.id}），已忽略`);
      continue;
    }
    if (next.widgets[w.id]) {
      warnNet(`控件 id 重复："${w.id}"，后一个已忽略`);
      continue;
    }
    if (w.type === 'pad') {
      if (hasTouchArea) {
        warnNet(`一屏最多一个触摸区，pad 控件 "${w.id}" 已忽略`);
        continue;
      }
      hasTouchArea = true;
    }
    const def = w as unknown as Widget;
    checkFields(w, def.type);
    next.widgets[def.id] = def;
    next.order.push(def.id);
    if (def.type === 'log') next.logs[def.id] = keepLast(splitLines(def.value), def);
  }
  console.log(`[UI] screen ${next.screen?.id} theme=${theme} 控件 ${next.order.join(', ')}`);
  return next;
}

function applySet(prev: DashboardState, d: SetData): DashboardState {
  let widgets = prev.widgets;
  let logs = prev.logs;
  for (const [id, raw] of Object.entries(d)) {
    const def = widgets[id];
    if (!def) {
      warnNet(`set 里的控件 "${id}" 不在当前界面上，已忽略`);
      continue;
    }
    let next: Widget = def;
    let hasValue = false;
    let value: unknown;
    if (isRecord(raw)) {
      // 对象：属性补丁（PC 发来的数据不可信，按普通对象处理）
      const { id: patchId, type: patchType, value: patchValue, ...rest } = raw as Record<string, unknown>;
      if (patchId !== undefined || patchType !== undefined) {
        warnNet(`set 补丁不能修改 id / type（${id}），已忽略这两个字段`);
      }
      checkFields(rest, def.type);
      next = { ...def, ...rest } as Widget;
      if ('value' in raw) {
        hasValue = true;
        value = patchValue;
      }
    } else {
      hasValue = true;
      value = raw;
    }

    if (next.type === 'log') {
      const lines = hasValue ? [...(logs[id] ?? []), ...splitLines(value)] : (logs[id] ?? []);
      logs = { ...logs, [id]: keepLast(lines, next) };
    } else if (hasValue) {
      if (acceptsValue(next, value)) next = { ...next, value } as Widget;
      else warnNet(`${next.type} 控件 "${id}" 不接受值 ${JSON.stringify(value)}，已忽略`);
    }
    if (next !== def) widgets = { ...widgets, [id]: next };
  }
  return widgets === prev.widgets && logs === prev.logs ? prev : { ...prev, widgets, logs };
}

/** 开始接收 screen / set；返回取消订阅函数 */
export function startDashboard(): () => void {
  return connection.subscribe((msg) => {
    if (msg.t === 'welcome') commit(EMPTY);
    else if (msg.t === 'screen') {
      const next = applyScreen(msg.d);
      let hostEnglish: boolean | null = null;
      if (msg.d.lang === 'en' || msg.d.lang === 'zh') hostEnglish = msg.d.lang === 'en';
      else if (next.widgets['language-zh']) hostEnglish = true;
      else if (next.widgets['language-en']) hostEnglish = false;
      const request = acceptScreenLanguage(next.screen?.id === 'ark-standby', hostEnglish);
      if (request) connection.send('input', { w: request, v: 1 });
      commit(next);
    }
    else if (msg.t === 'set') commit(applySet(state, msg.d));
  });
}
