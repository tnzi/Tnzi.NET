<script setup lang="ts">
/**
 * TMobileMessages - the scrolling message area of a conversation page. Put
 * it in a `TMobilePage` with `messages` set; render the messages yourself in
 * the default slot (any components). New messages keep the list scrolled to
 * the newest one while the reader is at the newest edge.
 *
 * Positioning the page yourself (opening a conversation at a given turn):
 * call `reveal(el)` on the component; it scrolls that message into view and
 * stops following until the reader scrolls back to the newest edge. Or turn
 * following off with `follow = false` (or `suspend()`) while the page loads
 * and positions itself, then back on.
 */
import { computed, onBeforeUnmount, shallowRef, watch } from 'vue';
import { EngineMessages } from '../../engine/components';
import { ENGINE_SCROLL_AREA_CLASS } from '../../engine/shell';
import { usePageScroll } from '../../headless/page-scroll';
import { createMessageFollow, type MessageFollowMode, type MessageRevealOptions } from '../../headless/message-follow';

defineOptions({ name: 'TMobileMessages' });

const props = withDefaults(defineProps<{
  /** Newest message on top instead of at the bottom. */
  newestFirst?: boolean;
  /** Follow new messages only while scrolled to the newest edge. */
  scrollOnEdge?: boolean;
  /** Follow new messages at all. Off while the page positions itself (a deep link to a turn). */
  follow?: boolean;
}>(), { newestFirst: false, scrollOnEdge: true, follow: true });

defineSlots<{ default?: () => unknown }>();

const follower = createMessageFollow({
  newestFirst: () => props.newestFirst,
  onlyOnEdge: () => props.scrollOnEdge,
  enabled: () => props.follow,
});

// The engine's own following animates a glide nothing can stop, so it stays off and this component follows.
const engineRef = shallowRef<{ $el?: Element } | null>(null);
const pageScroll = usePageScroll();
const listEl = computed(() => (engineRef.value?.$el instanceof HTMLElement ? engineRef.value.$el : null));
const scrollEl = computed(() =>
  pageScroll.element.value ?? (listEl.value?.closest(`.${ENGINE_SCROLL_AREA_CLASS}`) as HTMLElement | null) ?? null,
);

let detach: (() => void) | null = null;
watch([scrollEl, listEl], ([scroller, list]) => {
  detach?.();
  detach = null;
  if (!scroller || !list) return;
  detach = follower.attach(scroller, list);
  if (props.follow) follower.scrollToNewest();
}, { immediate: true, flush: 'post' });

// Turning `follow` back on does not jump: the reader's position stays until the next message.
watch(() => props.follow, (on) => {
  if (!on) follower.cancel();
});

onBeforeUnmount(() => {
  detach?.();
  detach = null;
});

const following = computed(() => props.follow && follower.mode.value === 'follow');

defineExpose({
  /** Scroll a message (an element in the list, or a selector inside it) into view and stop following until the reader returns to the newest edge. */
  reveal: (target: Element | string, options?: MessageRevealOptions): boolean => follower.reveal(target, options),
  /** Stop following (and any glide in progress) until `resume()`. */
  suspend: (): void => follower.suspend(),
  /** Follow again; `{ scroll: true }` also goes to the newest message. */
  resume: (options?: { scroll?: boolean; animate?: boolean }): void => follower.resume(options),
  /** Go to the newest message now. */
  scrollToNewest: (options?: { animate?: boolean }): void => follower.scrollToNewest(options),
  /** Whether new messages are being followed. */
  following,
  /** `follow`, `untilEdge` (after `reveal`) or `paused` (after `suspend`). */
  mode: computed<MessageFollowMode>(() => follower.mode.value),
});
</script>

<template>
  <EngineMessages
    ref="engineRef"
    class="tnzi-mobile-messages"
    :new-messages-first="props.newestFirst"
    :scroll-messages="false"
    :scroll-messages-on-edge="props.scrollOnEdge"
    :auto-layout="false"
  >
    <slot />
  </EngineMessages>
</template>
