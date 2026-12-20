<script setup lang="ts">
/**
 * TListItem - one row of a `TList`: a leading icon (or `#prefix`: an avatar, a
 * checkbox), the title and a line of description, `#meta` on the right (a time,
 * a tag), and `#actions` (icon buttons) that show on hover or keyboard focus and
 * always on a touch screen.
 *
 * `clickable` makes the row one target (emits `select`; `href` makes it a link);
 * `#actions` stay their own targets. `selectable` puts a checkbox first
 * (`v-model:checked`), for a list with batch actions (`TSelectionBar`);
 * `selected` marks the open row of a split view.
 *
 * `to` makes the row a link through vue-router's `RouterLink` when the app
 * installed the router (else a plain link to it, when it is a string).
 * `chevron` puts a chevron at the end, for a row that opens a page of its own.
 * `unread` sets the title in the heavier weight with an accent dot before it
 * and says so to a screen reader; `ended` fades the row's text and icon (a past
 * event, a closed item) without touching its actions. `metaAlign="top"` puts
 * `#meta` on the title's line in a two-line row, where a time belongs; it is
 * centred by default.
 *
 * In a `TList`, `#actions` take a column as wide as the widest row's (a row
 * without actions keeps it empty), so `#meta` and the chevron end at the same x
 * on every row. A `#prefix` that renders nothing (an icon behind a `v-if`)
 * takes no room.
 */
import { computed, getCurrentInstance, inject, onBeforeUnmount, ref, useSlots, watch, type Component } from 'vue'
import { Icon } from '@iconify/vue'
import { LIST_ACTIONS_KEY, LIST_SIZE_KEY } from './list-context'
import { useElementSize } from '../../headless/useElementSize'
import { useControlsText } from '../controls/controls-text'

const props = withDefaults(
  defineProps<{
    title: string
    description?: string
    icon?: string
    clickable?: boolean
    href?: string
    selected?: boolean
    selectable?: boolean
    checked?: boolean
    /** The checkbox's accessible name; the title by default. */
    checkLabel?: string
    /** A vue-router location: the row is a link to it. */
    to?: string | Record<string, unknown>
    /** A chevron at the end: the row opens a page of its own. */
    chevron?: boolean
    /** Not seen yet: a heavier title, an accent dot, and "Unread" for a screen reader. */
    unread?: boolean
    /** Over (a past event, a closed item): text and icon faded. */
    ended?: boolean
    /** Where `#meta` sits in a two-line row: on the title's line (`top`) or centred. */
    metaAlign?: 'center' | 'top'
  }>(),
  {
    description: '',
    icon: '',
    clickable: false,
    href: undefined,
    selected: false,
    selectable: false,
    checked: false,
    checkLabel: undefined,
    to: undefined,
    chevron: false,
    unread: false,
    ended: false,
    metaAlign: 'center',
  },
)

const emit = defineEmits<{ select: []; 'update:checked': [checked: boolean] }>()

const injectedSize = inject(LIST_SIZE_KEY, null)
const size = computed(() => injectedSize?.value ?? 'md')
const words = useControlsText()
const routerLink = getCurrentInstance()?.appContext.components.RouterLink as Component | undefined
const viaRouter = computed(() => props.to !== undefined && Boolean(routerLink))
const linkHref = computed(() => props.href ?? (typeof props.to === 'string' ? props.to : undefined))
const element = computed<string | Component>(() =>
  viaRouter.value ? routerLink! : linkHref.value ? 'a' : props.clickable ? 'button' : 'div',
)
const interactive = computed(() => element.value !== 'div')

/* The list's actions column: report this row's width, reserve the widest. */
const slots = useSlots()
const actionsColumn = inject(LIST_ACTIONS_KEY, null)
const actionsInner = ref<HTMLElement | null>(null)
const { width: actionsWidth } = useElementSize(actionsInner, { box: 'border-box' })
const row = Symbol('list-row')
if (actionsColumn) {
  watch(
    [actionsWidth, () => Boolean(slots.actions)],
    ([width, has]) => actionsColumn.report(row, has ? width : null),
    { immediate: true },
  )
  onBeforeUnmount(() => actionsColumn.report(row, null))
}
const reserved = computed(() => actionsColumn?.width.value ?? 0)
/* The column's own end padding on top (the box is border-box). */
const actionsStyle = computed(() =>
  reserved.value > 0 ? { minWidth: `calc(${reserved.value}px + var(--tnzi-ai-pad-xs))` } : undefined,
)
</script>

<template>
  <div
    class="t-list-item"
    :class="[`t-list-item--${size}`, { 'is-selected': selected, 'is-checked': checked, 'is-interactive': interactive, 'is-unread': unread, 'is-ended': ended }]"
    role="listitem"
    data-list-item
  >
    <label v-if="selectable" class="t-list-item__check" @click.stop>
      <input
        type="checkbox"
        :checked="checked"
        :aria-label="checkLabel ?? title"
        @change="emit('update:checked', ($event.target as HTMLInputElement).checked)"
      />
    </label>
    <component
      :is="element"
      v-bind="viaRouter ? { to } : { href: linkHref }"
      :type="element === 'button' ? 'button' : undefined"
      class="t-list-item__main"
      :class="{ 'is-interactive': interactive, 'has-description': description || $slots.description, 'is-meta-top': metaAlign === 'top' }"
      :aria-current="selected ? 'true' : undefined"
      @click="clickable && emit('select')"
    >
      <span v-if="$slots.prefix || icon" class="t-list-item__prefix">
        <slot name="prefix"><Icon v-if="icon" :icon="icon" aria-hidden="true" /></slot>
      </span>
      <span class="t-list-item__text">
        <span class="t-list-item__title">
          <span v-if="unread" class="t-list-item__unread" data-list-unread><span class="sr-only">{{ words.unread }}</span></span>{{ title }}
        </span>
        <span v-if="description || $slots.description" class="t-list-item__desc"><slot name="description">{{ description }}</slot></span>
      </span>
      <span v-if="$slots.meta" class="t-list-item__meta"><slot name="meta" /></span>
      <Icon v-if="chevron" icon="lucide:chevron-right" class="t-list-item__chevron" aria-hidden="true" data-list-chevron />
    </component>
    <div v-if="$slots.actions" class="t-list-item__actions" :style="actionsStyle" @click.stop>
      <div ref="actionsInner" class="t-list-item__actions-inner"><slot name="actions" /></div>
    </div>
    <div v-else-if="reserved > 0" class="t-list-item__actions" :style="actionsStyle" aria-hidden="true" data-list-actions-spacer />
  </div>
</template>

<style scoped>
.t-list-item {
  --t-list-row: var(--tnzi-ai-row-height-md);
  position: relative;
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-height: var(--t-list-row);
  border-radius: var(--tnzi-ai-radius-control);
}
.t-list-item--sm { --t-list-row: var(--tnzi-ai-row-height-sm); }
.t-list-item--lg { --t-list-row: var(--tnzi-ai-row-height-lg); }
.t-list-item.is-selected,
.t-list-item.is-checked {
  background: var(--tnzi-ai-fill-ghost-selected);
}
.t-list-item__check {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: var(--tnzi-ai-height-sm);
  height: var(--tnzi-ai-height-sm);
  cursor: pointer;
}
.t-list-item__check input {
  width: 16px;
  height: 16px;
  margin: 0;
  accent-color: var(--tnzi-ai-accent);
}
.t-list-item__main {
  display: flex;
  flex: 1;
  align-items: center;
  gap: var(--tnzi-ai-gap-md);
  min-width: 0;
  min-height: var(--t-list-row);
  box-sizing: border-box;
  padding: 0 var(--tnzi-ai-pad-sm);
  border: none;
  border-radius: inherit;
  background: none;
  color: var(--tnzi-ai-text);
  font: inherit;
  text-align: left;
  text-decoration: none;
}
.t-list-item__main.is-interactive {
  cursor: pointer;
}
/* Room above and below a title with a line of description (52px in any tier
   up to lg). A single line has none: it is centred in the tier's height, so a
   one-line small row is exactly row-height-sm. */
.t-list-item__main.has-description {
  padding-block: var(--tnzi-ai-space-xs);
}
/* The whole row takes the hover fill, its actions and checkbox included (they
   show on the row's hover too). Not `:has(... :hover)`: a `:hover` inside
   `:has()` / `:is()` / `:where()` sends some PostCSS hover plugins into an
   endless loop (gate: __tests__/conventions/hover-media-consumers.test.ts). */
.t-list-item.is-interactive:hover:not(.is-selected, .is-checked) {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-list-item__main:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset-inset);
}
.t-list-item__prefix {
  display: inline-flex;
  flex: none;
  align-items: center;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-control-icon-size-lg);
}
.t-list-item__text {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
}
.t-list-item__title,
.t-list-item__desc {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-list-item__title {
  font-size: var(--tnzi-ai-type-body-lg-size);
  line-height: var(--tnzi-ai-type-body-lg-line-height);
}
.t-list-item__desc {
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-type-caption-size);
  line-height: var(--tnzi-ai-type-caption-line-height);
}
.t-list-item__main.is-meta-top.has-description {
  align-items: flex-start;
}
.t-list-item__main.is-meta-top.has-description .t-list-item__prefix {
  align-self: center;
}
.t-list-item__main.is-meta-top.has-description .t-list-item__meta {
  min-height: var(--tnzi-ai-type-body-lg-line-height);
}
.t-list-item__chevron {
  flex: none;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-control-icon-size-sm);
}
/* Not seen yet: the heavier title and an accent dot before it. */
.t-list-item.is-unread .t-list-item__title {
  font-weight: 600;
}
.t-list-item__unread {
  display: inline-block;
  width: 7px;
  height: 7px;
  margin-right: 6px;
  border-radius: 50%;
  background: var(--tnzi-ai-accent);
  vertical-align: 0.12em;
}
/* Over: the words and the icon step back; the actions keep their colour. */
.t-list-item.is-ended .t-list-item__title {
  color: var(--tnzi-ai-text-secondary);
}
.t-list-item.is-ended .t-list-item__desc,
.t-list-item.is-ended .t-list-item__prefix {
  color: var(--tnzi-ai-text-tertiary);
}
.t-list-item.is-ended .t-list-item__prefix {
  opacity: 0.7;
}
.t-list-item__meta {
  display: flex;
  flex: none;
  align-items: center;
  gap: var(--tnzi-ai-gap-sm);
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
}
/* The row's own actions: in view on hover and keyboard focus, always without hover. */
.t-list-item__actions {
  display: flex;
  flex: none;
  align-items: center;
  justify-content: flex-end;
  padding-right: var(--tnzi-ai-pad-xs);
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-list-item__actions-inner {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
}
/* A prefix slot that rendered nothing (its icon behind a `v-if`) takes no room. */
.t-list-item__prefix:empty {
  display: none;
}
.t-list-item:hover .t-list-item__actions,
.t-list-item:focus-visible .t-list-item__actions,
.t-list-item:has(:focus-visible) .t-list-item__actions {
  opacity: 1;
}
@media (hover: none) {
  .t-list-item__actions {
    opacity: 1;
  }
}
</style>
