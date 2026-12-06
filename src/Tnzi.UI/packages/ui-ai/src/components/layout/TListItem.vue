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
 */
import { computed, inject } from 'vue'
import { Icon } from '@iconify/vue'
import { LIST_SIZE_KEY } from './list-context'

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
  }>(),
  { description: '', icon: '', clickable: false, href: undefined, selected: false, selectable: false, checked: false, checkLabel: undefined },
)

const emit = defineEmits<{ select: []; 'update:checked': [checked: boolean] }>()

const injectedSize = inject(LIST_SIZE_KEY, null)
const size = computed(() => injectedSize?.value ?? 'md')
const element = computed(() => (props.href ? 'a' : props.clickable ? 'button' : 'div'))
</script>

<template>
  <div
    class="t-list-item"
    :class="[`t-list-item--${size}`, { 'is-selected': selected, 'is-checked': checked, 'is-interactive': element !== 'div' }]"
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
      :href="href"
      :type="element === 'button' ? 'button' : undefined"
      class="t-list-item__main"
      :class="{ 'is-interactive': element !== 'div', 'has-description': description || $slots.description }"
      :aria-current="selected ? 'true' : undefined"
      @click="clickable && emit('select')"
    >
      <span v-if="$slots.prefix || icon" class="t-list-item__prefix">
        <slot name="prefix"><Icon :icon="icon" aria-hidden="true" /></slot>
      </span>
      <span class="t-list-item__text">
        <span class="t-list-item__title">{{ title }}</span>
        <span v-if="description || $slots.description" class="t-list-item__desc"><slot name="description">{{ description }}</slot></span>
      </span>
      <span v-if="$slots.meta" class="t-list-item__meta"><slot name="meta" /></span>
    </component>
    <div v-if="$slots.actions" class="t-list-item__actions" @click.stop>
      <slot name="actions" />
    </div>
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
  gap: var(--tnzi-ai-gap-xs);
  padding-right: var(--tnzi-ai-pad-xs);
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-list-item:hover .t-list-item__actions,
.t-list-item:focus-within .t-list-item__actions {
  opacity: 1;
}
@media (hover: none) {
  .t-list-item__actions {
    opacity: 1;
  }
}
</style>
