import { useSyncExternalStore } from 'react';

import { connection, type HistoryEntry, type LinkState, type LinkStatus } from './connection';

export function useLinkState(): LinkState {
  return useSyncExternalStore(connection.subscribeState, connection.getState);
}

/** 只关心状态时用这个：延迟、重连计数变化不会触发重新渲染 */
export function useLinkStatus(): LinkStatus {
  return useSyncExternalStore(connection.subscribeState, () => connection.getState().status);
}

export function useHistory(): HistoryEntry[] {
  return useSyncExternalStore(connection.subscribeHistory, connection.getHistory);
}
