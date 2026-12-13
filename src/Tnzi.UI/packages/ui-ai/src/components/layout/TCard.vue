<script setup lang="ts">
/**
 * TCard - one thing in a card list (a project, an app, a device, a saved page).
 *
 * A tinted surface without a border (`variant="filled"`, the default), or
 * `outlined` / `elevated` where a card must stand off a tinted area. Head: an
 * icon tile (`icon`, or `#icon` for a picture in the tile: an app's own icon,
 * cut to the tile's size and corners; or `#media` for a picture across the top), the title, a `tag` beside it, and
 * `#extra` at the top right for the card's own icon actions (a "more" menu);
 * then the description (two lines at most, so a grid stays even), the default
 * slot, and `#footer` (meta: a time, an owner) / `#actions` (text buttons,
 * `variant="secondary"`).
 *
 * The whole card is one target when `clickable` (emits `select`) or when it has
 * an `href` (a link: opening it in a new tab works). That target is the title,
 * a `<button>` or an `<a>` named by the title (and described by the
 * description), stretched over the card so a click anywhere on it counts. The
 * controls in `#extra`, `#actions` and the body are not inside it: they sit
 * above it, are reached by Tab after it with their own names, and a click on
 * one never selects the card. `selected` marks the card chosen (selection
 * mode, the open one in a split view; `aria-pressed` on a button card).
 */
import { computed, ref, useId } from 'vue'
import { Icon } from '@iconify/vue'
import TTag from '../controls/TTag.vue'

const props = withDefaults(
  defineProps<{
    title: string
    description?: string
    /** Iconify name for the tile at the head. Ignored when `thumbnail` or `#media` is set. */
    icon?: string
    /** An image across the top (a preview). */
    thumbnail?: string
    /** A short status word beside the title. */
    tag?: string
    /** The tag's tone, as a `TTag`'s (`success`, `warning`, ...); a plain grey word when unset. */
    tagTone?: 'neutral' | 'accent' | 'success' | 'warning' | 'danger' | 'info'
    selected?: boolean
    clickable?: boolean
    /** The card is a link to this address. */
    href?: string
    variant?: 'filled' | 'outlined' | 'elevated'
    /** `sm` for a dense grid (12px inside), `md` (16px) by default. */
    size?: 'sm' | 'md'
  }>(),
  {
    description: '',
    icon: '',
    thumbnail: '',
    tag: '',
    tagTone: undefined,
    selected: false,
    clickable: false,
    href: undefined,
    variant: 'filled',
    size: 'md',
  },
)

const emit = defineEmits<{ select: [] }>()

const target = computed(() => (props.href ? 'a' : props.clickable ? 'button' : null))
const interactive = computed(() => target.value !== null)
const targetEl = ref<HTMLElement | null>(null)
const descId = `t-card-desc-${useId()}`

/* A click on the card that came neither from its target nor from a control
   inside it (a script calling `click()` on the card) goes to the target, as it
   did when the whole card was the button. */
const CONTROL = 'a, button, input, select, textarea, label, summary, [tabindex], [contenteditable], [role="button"], [role="link"], [role="menuitem"], [role="checkbox"], [role="switch"], [role="tab"]'
function onCardClick(event: MouseEvent): void {
  const el = targetEl.value
  if (!el || event.defaultPrevented) return
  const from = event.target as Element | null
  if (from && (el.contains(from) || from.closest(CONTROL))) return
  el.click()
}
</script>

<template>
  <div
    class="t-card"
    :class="[`t-card--${variant}`, `t-card--${size}`, { 'is-selected': selected, 'is-interactive': interactive }]"
    data-card
    @click="onCardClick"
  >
    <div v-if="$slots.media || thumbnail" class="t-card__media">
      <slot name="media">
        <img :src="thumbnail" alt="" />
      </slot>
    </div>

    <div class="t-card__head">
      <span
        v-if="($slots.icon || icon) && !thumbnail && !$slots.media"
        class="t-card__icon"
        :class="{ 't-card__icon--custom': $slots.icon }"
        aria-hidden="true"
      >
        <slot name="icon"><Icon :icon="icon" /></slot>
      </span>
      <component
        :is="target"
        v-if="target"
        ref="targetEl"
        :href="href"
        :type="target === 'button' ? 'button' : undefined"
        class="t-card__title t-card__target"
        :aria-pressed="target === 'button' ? selected : undefined"
        :aria-describedby="description ? descId : undefined"
        data-card-target
        @click="clickable && emit('select')"
      >{{ title }}</component>
      <span v-else class="t-card__title">{{ title }}</span>
      <TTag v-if="tag && tagTone" :tone="tagTone" size="tiny" data-card-tag>{{ tag }}</TTag>
      <span v-else-if="tag" class="t-card__tag" data-card-tag>{{ tag }}</span>
      <span v-if="$slots.extra" class="t-card__extra t-card__control" @click.stop>
        <slot name="extra" />
      </span>
    </div>

    <p v-if="description" :id="descId" class="t-card__desc">{{ description }}</p>

    <slot />

    <div v-if="$slots.footer || $slots.actions" class="t-card__foot">
      <div v-if="$slots.footer" class="t-card__footer"><slot name="footer" /></div>
      <div v-if="$slots.actions" class="t-card__actions t-card__control" @click.stop>
        <slot name="actions" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.t-card {
  position: relative;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: var(--tnzi-ai-gap-sm);
  width: 100%;
  min-width: 0;
  padding: var(--tnzi-ai-card-padding, var(--tnzi-ai-pad-lg));
  border: none;
  border-radius: var(--tnzi-ai-card-radius, var(--tnzi-ai-radius-surface));
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  text-align: left;
  text-decoration: none;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-card--sm {
  padding: var(--tnzi-ai-card-padding, var(--tnzi-ai-pad-md));
  gap: var(--tnzi-ai-gap-xs);
}
.t-card--outlined {
  background: transparent;
  box-shadow: inset 0 0 0 var(--tnzi-ai-border-width) var(--tnzi-ai-border);
}
.t-card--elevated {
  background: var(--tnzi-ai-surface);
  box-shadow: var(--tnzi-ai-shadow-sm);
}
.t-card.is-interactive {
  cursor: pointer;
}
.t-card--filled.is-interactive:hover {
  background: var(--tnzi-ai-fill-card-hover);
}
.t-card--outlined.is-interactive:hover,
.t-card--elevated.is-interactive:hover {
  background: var(--tnzi-ai-fill-card);
}
/* The card's target: the title, stretched over the whole card by its ::after,
   which also draws the card's focus ring. */
.t-card__target {
  padding: 0;
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  font-weight: var(--tnzi-ai-font-weight-heading);
  text-align: inherit;
  text-decoration: none;
  cursor: pointer;
}
.t-card__target::after {
  content: '';
  position: absolute;
  inset: 0;
  z-index: 0;
  border-radius: var(--tnzi-ai-card-radius, var(--tnzi-ai-radius-surface));
}
.t-card__target:focus-visible {
  outline: none;
}
.t-card__target:focus-visible::after {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
/* What a person can press inside the card sits above the stretched target. */
.t-card__control,
.t-card.is-interactive :deep(:where(a, button, input, select, textarea, label, summary, [tabindex], [role='button'], [role='link'], [role='menuitem'], [role='checkbox'], [role='switch'], [role='tab']):not(.t-card__target)) {
  position: relative;
  z-index: 1;
}
.t-card.is-selected {
  background: var(--tnzi-ai-accent-soft);
  box-shadow: inset 0 0 0 var(--tnzi-ai-border-width) var(--tnzi-ai-accent-border);
}
/* The picture runs to the card's edges, its top corners the card's. */
.t-card__media {
  margin: calc(-1 * var(--tnzi-ai-card-padding, var(--tnzi-ai-pad-lg)));
  margin-bottom: 0;
  overflow: hidden;
  border-radius: var(--tnzi-ai-card-radius, var(--tnzi-ai-radius-surface)) var(--tnzi-ai-card-radius, var(--tnzi-ai-radius-surface)) 0 0;
  background: var(--tnzi-ai-fill-secondary);
}
.t-card--sm .t-card__media {
  margin: calc(-1 * var(--tnzi-ai-card-padding, var(--tnzi-ai-pad-md)));
  margin-bottom: 0;
}
.t-card__media :deep(img) {
  display: block;
  width: 100%;
  aspect-ratio: 16 / 9;
  object-fit: cover;
}
.t-card__head {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  min-width: 0;
}
.t-card__icon {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-height-sm);
  height: var(--tnzi-ai-height-sm);
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
/* A picture of its own fills the tile and is cut to its corners. */
.t-card__icon--custom {
  overflow: hidden;
}
.t-card__icon--custom > :deep(img),
.t-card__icon--custom > :deep(svg),
.t-card__icon--custom > :deep(picture),
.t-card__icon--custom > :deep(video) {
  display: block;
  width: 100%;
  height: 100%;
  object-fit: cover;
}
.t-card__title {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  font-weight: var(--tnzi-ai-font-weight-heading);
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-card__tag {
  flex: none;
  padding: 2px 8px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-2xs);
}
.t-card__extra {
  display: flex;
  flex: none;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  margin: -4px -6px -4px 0;
}
/* Two lines then an ellipsis: cards in a grid stay the same height. */
.t-card__desc {
  display: -webkit-box;
  margin: 0;
  overflow: hidden;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-font-size-sm);
  line-height: 1.55;
  -webkit-line-clamp: 2;
  line-clamp: 2;
  -webkit-box-orient: vertical;
}
.t-card__foot {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  margin-top: auto;
}
.t-card__footer {
  flex: 1;
  min-width: 0;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
}
.t-card__actions {
  display: flex;
  flex: none;
  gap: var(--tnzi-ai-gap-xs);
  margin-left: auto;
}
</style>
