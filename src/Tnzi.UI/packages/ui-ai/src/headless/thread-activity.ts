/**
 * The tooltip of a row in a conversation list: when the conversation was last
 * active, then (on a second line) where it came from. `TThreadList` shows it on
 * every row, and a list of the application's own in the same sidebar (sessions,
 * jobs) uses the same function so its rows read the same.
 *
 * The time is relative within a week and a date past it (`formatActivityTime`).
 * In a component, `useThreadActivityTooltip` (`components/chat/thread-activity-tooltip.ts`)
 * gives it in the interface's language on the shared clock. It is not here:
 * `useAiI18n` carries the English catalogue, which the headless entry leaves out.
 */
import { formatAiMessage, type AiLocaleMessages } from '../i18n/index'
import { formatActivityTime } from './relative-time'

/** The times a row may know; the first one present is when it was last active. */
export interface ActivityTimes {
  /** Last activity of any kind (ISO, epoch ms or a Date). */
  readonly updatedAt?: string | number | Date | null
  /** When the user last wrote in it. */
  readonly userMessageAt?: string | number | Date | null
  /** When it was created. */
  readonly createdAt?: string | number | Date | null
}

/** When a row was last active: `updatedAt`, else `userMessageAt`, else `createdAt`; `null` when it has none. */
export function lastActiveAt(times: ActivityTimes): string | number | Date | null {
  return times.updatedAt ?? times.userMessageAt ?? times.createdAt ?? null
}

/**
 * The tooltip text: "Last active 5 minutes ago" ("最后活动：5分钟前"), and the
 * origin's label on a second line when there is one. Only the origin when the
 * time is missing or invalid; empty when both are.
 */
export function threadActivityTooltip(
  times: ActivityTimes,
  options: { readonly now: number; readonly messages: AiLocaleMessages; readonly origin?: string | null },
): string {
  const at = lastActiveAt(times)
  const time = at == null ? '' : formatActivityTime(at, options.now, options.messages.recents.dateLocale)
  const lines = [
    time ? formatAiMessage(options.messages.recents.lastActive, { time }) : '',
    options.origin?.trim() ?? '',
  ]
  return lines.filter(Boolean).join('\n')
}
