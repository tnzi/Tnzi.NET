/**
 * `threadActivityTooltip` (headless/thread-activity.ts) in the interface's
 * language, on the shared clock: the row tooltip of `TThreadList`, for a list
 * of the application's own to read the same.
 */
import { computed, type ComputedRef } from 'vue'
import { useAiI18n } from '../../i18n/index'
import { useRelativeClock } from '../../headless/relative-time'
import { threadActivityTooltip, type ActivityTimes } from '../../headless/thread-activity'

/**
 * For a component's setup: `const activityTooltip = useThreadActivityTooltip()`, then
 * `v-tooltip="activityTooltip(row, originLabel)"`. The time moves on every 30 seconds
 * while the component is mounted.
 */
export function useThreadActivityTooltip(): ComputedRef<(times: ActivityTimes, origin?: string | null) => string> {
  const t = useAiI18n()
  const now = useRelativeClock()
  return computed(() => {
    const messages = t.value
    const at = now.value
    return (times, origin) => threadActivityTooltip(times, { now: at, messages, origin })
  })
}
