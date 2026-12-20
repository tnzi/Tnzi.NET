<script setup lang="ts">
/**
 * TMobileMessages - the scrolling message area of a conversation page. Put
 * it in a `TMobilePage` with `messages` set; render the messages yourself in
 * the default slot (any components). New messages keep the list scrolled to
 * the newest one while the reader is at the newest edge, and so does content
 * growing in place (a reply streaming into the last message, an image
 * loading, messages wrapped in layers of the page's own). A reader who
 * scrolled up to read is never pulled down.
 *
 * `latest-button` shows a round "back to latest" button over the newest edge
 * while the reader is away from it (the `#latest` slot replaces it); the
 * exposed `atEnd` / `distanceFromEnd` and the `at-end-change` event say
 * where the reader is, for a button of the page's own.
 *
 * Positioning the page yourself (opening a conversation at a given turn):
 * call `reveal(el)` on the component; it scrolls that message into view and
 * stops following until the reader scrolls back to the newest edge. Or turn
 * following off with `follow = false` (or `suspend()`) while the page loads
 * and positions itself, then back on.
 */
import { computed, onBeforeUnmount, shallowRef, watch } from 'vue';
import { useMobileI18n } from '../../i18n';
import { EngineMessages } from '../../engine/components';
import { ENGINE_SCROLL_AREA_CLASS } from '../../engine/shell';
import { usePageScroll } from '../../headless/page-scroll';
import { createMessageFollow, type MessageFollowMode, type MessageRevealOptions } from '../../headless/message-follow';

defineOptions({ name: 'TMobileMessages', inheritAttrs: false });

const props = withDefaults(defineProps<{
  /** Newest message on top instead of at the bottom. */
  newestFirst?: boolean;
  /** Follow new messages only while scrolled to the newest edge. */
  scrollOnEdge?: boolean;
  /** Follow new messages at all. Off while the page positions itself (a deep link to a turn). */
  follow?: boolean;
  /** Show a "back to latest" button while the reader is away from the newest edge. */
  latestButton?: boolean;
  /** How far from the newest edge (px) before the button shows. */
  latestThreshold?: number;
  /** The button's accessible name (default: the built-in "Back to latest"). */
  latestLabel?: string;
}>(), { newestFirst: false, scrollOnEdge: true, follow: true, latestButton: false, latestThreshold: 80, latestLabel: undefined });

const emit = defineEmits<{
  /** The reader reached (`true`) or left (`false`) the newest edge. */
  (e: 'at-end-change', atEnd: boolean): void;
}>();

defineSlots<{
  default?: () => unknown;
  /** Replaces the "back to latest" button (shown while it would show). */
  latest?: (props: { distance: number; scrollToLatest: () => void }) => unknown;
}>();

const { t } = useMobileI18n();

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
const atEnd = computed(() => follower.atEnd.value);
const distanceFromEnd = computed(() => follower.distanceFromEnd.value);
watch(atEnd, (value) => emit('at-end-change', value));

const showLatest = computed(() => props.latestButton && !atEnd.value && distanceFromEnd.value > props.latestThreshold);

/** Back to the newest message, and follow again. */
function scrollToLatest(): void {
  follower.resume({ scroll: true, animate: true });
}

defineExpose({
  /** Scroll a message (an element in the list, or a selector inside it) into view and stop following until the reader returns to the newest edge. */
  reveal: (target: Element | string, options?: MessageRevealOptions): boolean => follower.reveal(target, options),
  /** Stop following (and any glide in progress) until `resume()`. */
  suspend: (): void => follower.suspend(),
  /** Follow again; `{ scroll: true }` also goes to the newest message. */
  resume: (options?: { scroll?: boolean; animate?: boolean }): void => follower.resume(options),
  /** Go to the newest message now. */
  scrollToNewest: (options?: { animate?: boolean }): void => follower.scrollToNewest(options),
  /** Glide to the newest message and follow again (what the "back to latest" button does). */
  scrollToLatest,
  /** At the newest edge (or gliding there). */
  atEnd,
  /** Pixels between what is visible and the newest edge. */
  distanceFromEnd,
  /** Whether new messages are being followed. */
  following,
  /** `follow`, `untilEdge` (after `reveal`) or `paused` (after `suspend`). */
  mode: computed<MessageFollowMode>(() => follower.mode.value),
});
</script>

<template>
  <div
    v-if="props.latestButton && props.newestFirst"
    class="tnzi-mobile-messages__latest tnzi-mobile-messages__latest--top"
    data-tnzi-follow-ignore
  >
    <template v-if="showLatest">
      <slot name="latest" :distance="distanceFromEnd" :scroll-to-latest="scrollToLatest">
        <button type="button" class="tnzi-mobile-messages__latest-button" :aria-label="props.latestLabel ?? t('messages.latest')" @click="scrollToLatest">
          <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
            <path d="M12 19V5M5 12l7-7 7 7" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
      </slot>
    </template>
  </div>
  <EngineMessages
    ref="engineRef"
    v-bind="$attrs"
    class="tnzi-mobile-messages"
    :new-messages-first="props.newestFirst"
    :scroll-messages="false"
    :scroll-messages-on-edge="props.scrollOnEdge"
    :auto-layout="false"
  >
    <slot />
  </EngineMessages>
  <div
    v-if="props.latestButton && !props.newestFirst"
    class="tnzi-mobile-messages__latest"
    data-tnzi-follow-ignore
  >
    <template v-if="showLatest">
      <slot name="latest" :distance="distanceFromEnd" :scroll-to-latest="scrollToLatest">
        <button type="button" class="tnzi-mobile-messages__latest-button" :aria-label="props.latestLabel ?? t('messages.latest')" @click="scrollToLatest">
          <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
            <path d="M12 5v14M5 12l7 7 7-7" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
      </slot>
    </template>
  </div>
</template>

<style>
/*
 * A zero-height strip stuck to the newest edge of the scrolling area: the
 * button floats over the messages there without taking room in the list.
 */
.tnzi-mobile-messages__latest {
  position: sticky;
  bottom: var(--tnzi-mobile-messages-latest-gap, 12px);
  z-index: 2;
  height: 0;
  display: flex;
  justify-content: center;
  align-items: flex-end;
  pointer-events: none;
}
.tnzi-mobile-messages__latest--top {
  top: var(--tnzi-mobile-messages-latest-gap, 12px);
  bottom: auto;
  align-items: flex-start;
}
.tnzi-mobile-messages__latest > * {
  pointer-events: auto;
}
.tnzi-mobile-messages__latest-button {
  flex: none;
  width: 40px;
  height: 40px;
  margin: 0;
  padding: 0;
  border: 1px solid var(--tnzi-mobile-list-border, var(--tnzi-mobile-default-list-border));
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  background: var(--tnzi-mobile-list-bg, var(--tnzi-mobile-default-list-bg));
  color: var(--tnzi-mobile-text, var(--tnzi-mobile-default-text));
  box-shadow: 0 2px 10px rgba(0, 0, 0, 0.15);
  cursor: pointer;
}
</style>
