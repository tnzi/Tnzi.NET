/**
 * The "New" line of a conversation: where the rows that came while the reader was away begin.
 *
 * When the page is hidden or its window loses focus, the last row on screen is remembered as read.
 * When the reader is back, the first row after it that is not their own becomes the marker, and the
 * thread draws a line above it. Their own messages (sent from another tab or device, queued ones the
 * server wrote) do not count. The line stays until the reader types or sends, or the conversation
 * changes; leaving again while it is drawn keeps the earlier read point, so the line never moves
 * past rows the reader has not seen.
 */
import { getCurrentScope, onScopeDispose, ref, watch, type Ref, type WatchSource } from 'vue';

/** What the marker needs of a row. */
export interface NewRowsMarkerRow {
  readonly id: string;
  readonly role: string;
}

/**
 * The id of the first row after `lastReadId` that is not the reader's own (`role` `'user'`); null when
 * there is none, or when `lastReadId` is no longer among the rows (the list was replaced).
 * A null `lastReadId` means nothing was on screen: every row after the start counts.
 */
export function firstMissedRowId(rows: readonly NewRowsMarkerRow[], lastReadId: string | null): string | null {
  const start = lastReadId === null ? 0 : rows.findIndex((row) => row.id === lastReadId) + 1;
  if (lastReadId !== null && start === 0) return null;
  for (let i = start; i < rows.length; i += 1) {
    if (rows[i]!.role !== 'user') return rows[i]!.id;
  }
  return null;
}

/** The page is hidden or its window does not have focus. */
export function isPageAway(): boolean {
  if (typeof document === 'undefined') return false;
  if (document.visibilityState === 'hidden') return true;
  return typeof document.hasFocus === 'function' && !document.hasFocus();
}

export interface UseNewRowsMarkerOptions {
  /** The conversation's rows, oldest first. */
  rows: () => readonly NewRowsMarkerRow[];
  /** Changes when another conversation is on screen; the line goes with it. */
  key?: WatchSource<unknown>;
  /** Changes when the reader types (the composer's text); the line goes. */
  typing?: WatchSource<unknown>;
  /** Off: no line, and nothing remembered. Default on. */
  enabled?: () => boolean;
}

export interface UseNewRowsMarkerReturn {
  /** The id of the row to draw the line above; null for no line. */
  markerRowId: Readonly<Ref<string | null>>;
  /** Takes the line away (the reader sent a message). */
  clear: () => void;
  /** The page went away (exposed for hosts that track it themselves, and for tests). */
  leave: () => void;
  /** The page is back. */
  arrive: () => void;
}

export function useNewRowsMarker(options: UseNewRowsMarkerOptions): UseNewRowsMarkerReturn {
  const markerRowId = ref<string | null>(null);
  const enabled = () => options.enabled?.() ?? true;
  /** Set while away: the last row on screen when the reader left (null for an empty conversation). */
  let readPoint: { id: string | null } | null = null;
  /** The read point of a line still drawn, kept when the reader leaves again. */
  let drawnFrom: string | null = null;

  function leave(): void {
    if (!enabled() || readPoint) return;
    if (markerRowId.value !== null) {
      readPoint = { id: drawnFrom };
      return;
    }
    const rows = options.rows();
    readPoint = { id: rows.length > 0 ? rows[rows.length - 1]!.id : null };
  }

  function arrive(): void {
    const point = readPoint;
    readPoint = null;
    if (!point || !enabled()) return;
    const missed = firstMissedRowId(options.rows(), point.id);
    if (missed !== null) {
      markerRowId.value = missed;
      drawnFrom = point.id;
    }
  }

  function clear(): void {
    markerRowId.value = null;
    drawnFrom = null;
  }

  if (options.key !== undefined) {
    watch(options.key, () => {
      clear();
      readPoint = null;
    });
  }
  if (options.typing !== undefined) watch(options.typing, clear);

  if (typeof document !== 'undefined' && typeof window !== 'undefined') {
    const onChange = () => (isPageAway() ? leave() : arrive());
    document.addEventListener('visibilitychange', onChange);
    window.addEventListener('blur', onChange);
    window.addEventListener('focus', onChange);
    if (getCurrentScope()) {
      onScopeDispose(() => {
        document.removeEventListener('visibilitychange', onChange);
        window.removeEventListener('blur', onChange);
        window.removeEventListener('focus', onChange);
      });
    }
  }

  return { markerRowId, clear, leave, arrive };
}
