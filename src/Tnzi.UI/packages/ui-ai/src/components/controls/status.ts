/**
 * The status vocabulary: one word and one colour for each state a thing of an
 * app can be in (a build, a run, an import, a merge, a domain check), so the
 * same state reads the same on every page.
 *
 * | status      | means                                   | tone      |
 * |-------------|-----------------------------------------|-----------|
 * | `pending`   | waiting its turn, not started           | `neutral` |
 * | `running`   | under way                               | `info`    |
 * | `success`   | finished and worked                     | `success` |
 * | `attention` | stopped on the person: they must act    | `warning` |
 * | `failed`    | finished and did not work               | `danger`  |
 * | `ended`     | stopped, cancelled or expired: no verdict | `neutral` |
 *
 * `TStatusTag` draws it; `statusTone` gives the tone to a list row, a card's
 * badge or a `TBadge` dot that shows the same state without the tag.
 *
 * Imports nothing, so a page can map its own states to these without loading a
 * component.
 */

export const STATUS_KINDS = ['pending', 'running', 'success', 'attention', 'failed', 'ended'] as const;
export type StatusKind = (typeof STATUS_KINDS)[number];

/** The tones a status uses: a subset of `TTag`'s. */
export type StatusTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

const TONES: Readonly<Record<StatusKind, StatusTone>> = {
  pending: 'neutral',
  running: 'info',
  success: 'success',
  attention: 'warning',
  failed: 'danger',
  ended: 'neutral',
};

/** The tone of a status. */
export function statusTone(status: StatusKind): StatusTone {
  return TONES[status];
}

export function isStatusKind(value: unknown): value is StatusKind {
  return typeof value === 'string' && (STATUS_KINDS as readonly string[]).includes(value);
}

/**
 * How urgent a status is, for picking the one to show when several are
 * summed up (a group's badge): failed, then attention, then running.
 * Higher is more urgent.
 */
export function statusUrgency(status: StatusKind): number {
  switch (status) {
    case 'failed':
      return 5;
    case 'attention':
      return 4;
    case 'running':
      return 3;
    case 'pending':
      return 2;
    case 'success':
      return 1;
    default:
      return 0;
  }
}
