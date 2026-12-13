/**
 * Bringing a given message of a conversation into view (`TChatApp`'s `revealMessage` and `openAt`): the transcript
 * is paged, so a message older than what is loaded is reached by asking for older pages until it is there.
 */

/** Pages asked for at most before a message is given up on. */
export const REVEAL_MAX_PAGES = 50

export interface LoadUntilMessageOptions {
  /** Whether the message is loaded now. */
  isLoaded: () => boolean
  /** Whether there are older messages to ask for. */
  hasOlder: () => boolean
  /** Asks for the next older page; resolves true when it arrived, false when nothing came. */
  loadOlder: () => Promise<boolean>
  /** False once the reveal no longer matters (another one began, the conversation changed): stop asking. */
  isCurrent?: () => boolean
  /** Waits after a page arrives, for the new messages to render. */
  afterPage?: () => Promise<void>
  /** Default {@link REVEAL_MAX_PAGES}. */
  maxPages?: number
}

/**
 * Asks for older pages until the message is loaded, there is nothing older, a page brings nothing, the reveal is no
 * longer current or `maxPages` were asked for. Resolves whether the message is loaded (and the reveal still current).
 */
export async function loadUntilMessage(options: LoadUntilMessageOptions): Promise<boolean> {
  const current = options.isCurrent ?? (() => true)
  const maxPages = options.maxPages ?? REVEAL_MAX_PAGES
  for (let page = 0; page < maxPages && !options.isLoaded(); page += 1) {
    if (!current() || !options.hasOlder()) break
    const arrived = await options.loadOlder()
    if (!arrived) break
    await options.afterPage?.()
  }
  return current() && options.isLoaded()
}

/**
 * Where to scroll a container so that `target` stands `topOffset` px below its top edge, clamped to what the
 * container can scroll to.
 */
export function revealTop(container: { scrollTop: number; scrollHeight: number; clientHeight: number; top: number }, targetTop: number, topOffset = 0): number {
  const wanted = container.scrollTop + targetTop - container.top - topOffset
  const max = Math.max(0, container.scrollHeight - container.clientHeight)
  return Math.min(max, Math.max(0, wanted))
}
