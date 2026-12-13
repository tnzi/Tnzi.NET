<template>
  <NCard
    size="small"
    class="t-entity-card t-surface-card"
    :class="{ 't-entity-card--clickable': clickable }"
    :bordered="bordered"
    :role="clickable ? 'button' : undefined"
    :tabindex="clickable ? 0 : undefined"
    @click="onActivate"
    @keydown="onKeydown"
  >
    <div v-if="hasHead" class="t-entity-card__head">
      <div v-if="props.title || $slots.title" class="t-entity-card__title" :title="props.title">
        <slot name="title">{{ props.title }}</slot>
      </div>
      <div v-if="props.tags.length || $slots.tags" class="t-entity-card__tags">
        <slot name="tags">
          <NTag
            v-for="(tag, i) in props.tags"
            :key="i"
            size="small"
            :type="tag.type ?? 'default'"
            :bordered="false"
            :title="tag.title"
          >
            {{ tag.label }}
          </NTag>
        </slot>
      </div>
    </div>
    <slot />
    <dl v-if="props.facts.length || $slots.facts" class="t-entity-card__facts">
      <slot name="facts">
        <div v-for="(fact, i) in props.facts" :key="i" class="t-entity-card__fact">
          <dt class="t-entity-card__fact-label">{{ fact.label }}</dt>
          <dd
            class="t-entity-card__fact-value"
            :class="fact.tone && fact.tone !== 'default' ? `t-entity-card__fact-value--${fact.tone}` : undefined"
            :title="fact.title"
          >
            {{ isBlank(fact.value) ? EMPTY_DASH : fact.value }}
          </dd>
        </div>
      </slot>
    </dl>
    <!-- Stop both activation keys as well as the click, and only stop: a native
         button activates on Space at keyup, so its keydown would otherwise also
         open the card behind it. -->
    <div
      v-if="$slots.actions"
      class="t-entity-card__actions"
      @click.stop
      @keydown.enter.stop
      @keydown.space.stop
    >
      <slot name="actions" />
    </div>
  </NCard>
</template>

<script setup lang="ts">
/**
 * TEntityCard: the standard chrome for an entity card inside a TCardPage grid.
 *
 * Encapsulates three concerns that every card page repeated (and that are easy
 * to get subtly wrong):
 *   1. Whole-card click opens the entity (route / detail drawer / edit). Opt in
 *      with `clickable`; emits `click`. Keyboard accessible (Enter / Space) with
 *      role="button" + tabindex so it is not mouse-only.
 *   2. A right-aligned actions footer (the `#actions` slot) whose clicks are
 *      stopped from bubbling to the card, so action buttons / popconfirms keep
 *      working without triggering the card's own navigation. (The `@click.stop`
 *      sits on the footer, an ancestor of the buttons, so the buttons still
 *      receive the event first; only the bubble up to the card is cut.)
 *   3. Consistent card chrome: rounded border, a static resting shadow, and a
 *      hover lift *only* when clickable, so a non-clickable card never offers a
 *      misleading "I'm tappable" affordance.
 *
 * Two standard areas frame the body, so cards of one grid line up:
 *   - the head: `title` (one line, ellipsised) and `tags` chips beside it
 *     (slots `title` / `tags` replace them);
 *   - the facts: `facts`, short `label: value` pairs in a two-column grid
 *     under the body (an empty value shows a dash; slot `facts` holds `<div>`
 *     rows of `<dt>`/`<dd>` of the page's own).
 *
 * The card body is the default slot; the page owns its bespoke content. Drop
 * this in place of a raw `<NCard size="small">` and move the action buttons
 * into `#actions`.
 *
 * (Doc comment in the script, not above the root element: a leading comment
 * node in `<template>` makes the component multi-root, which silently drops
 * class/style/attribute fallthrough from the grid cell onto the card.)
 */
import { computed } from 'vue'
import { NCard, NTag } from 'naive-ui'
import { EMPTY_DASH } from '../../utils/placeholders'
import type { ItemCardTag, ItemCardTone } from './TItemCard.vue'

export interface EntityCardFact {
  label: string
  /** Pre-formatted value; `null`, `undefined` and `''` show a dash. */
  value?: string | number | null
  /** Colour of the value (an overdue date reads `error`). */
  tone?: ItemCardTone
  /** `title` attribute of the value (the full text, an exact time). */
  title?: string
}

interface Props {
  /** Make the whole card a button: pointer cursor, hover lift, click + keyboard
   *  activation emit `click`. Leave false for cards with no "open" surface. */
  clickable?: boolean
  /** Forwarded to NCard. Cards keep their border by default. */
  bordered?: boolean
  /** The card's name, on one line at the top. */
  title?: string
  /** Chips beside the title (status, kind). */
  tags?: ItemCardTag[]
  /** `label: value` pairs under the body. */
  facts?: EntityCardFact[]
}

const props = withDefaults(defineProps<Props>(), {
  clickable: false,
  bordered: true,
  title: undefined,
  tags: () => [],
  facts: () => [],
})

const emit = defineEmits<{ click: [event: Event] }>()

const slots = defineSlots<{
  default?: () => unknown
  title?: () => unknown
  tags?: () => unknown
  facts?: () => unknown
  actions?: () => unknown
}>()

const hasHead = computed(() => !!(props.title || props.tags.length || slots.title || slots.tags))

function isBlank(value: EntityCardFact['value']): boolean {
  return value === null || value === undefined || value === ''
}

function onActivate(event: MouseEvent): void {
  if (!props.clickable) return
  emit('click', event)
}

function onKeydown(event: KeyboardEvent): void {
  if (!props.clickable) return
  if (event.key === 'Enter' || event.key === ' ') {
    // Space would otherwise scroll the page; Enter/Space both "activate".
    event.preventDefault()
    emit('click', event)
  }
}
</script>

<style scoped>
.t-entity-card {
  border-radius: var(--tnzi-admin-radius-md, 8px);
  border: var(--tnzi-surface-card-border);
  box-shadow: var(--tnzi-surface-card-shadow);
  /* Overrides naive's own Card colour on purpose: an entity card is always a
     card inside the list card, so it has to paint the stepped material or it
     has no edge against its parent at all. */
  background: var(--tnzi-surface-card-bg);
  transition: box-shadow 0.15s ease;
}
.t-entity-card--clickable {
  cursor: pointer;
}
.t-entity-card--clickable:hover {
  box-shadow: var(--tnzi-surface-card-shadow-hover);
}
.t-entity-card--clickable:focus-visible {
  outline: 2px solid var(--tnzi-primary, #6d5ce7);
  outline-offset: 2px;
}
.t-entity-card__head {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  margin-bottom: 8px;
}
.t-entity-card__title {
  flex: 0 1 auto;
  min-width: 0;
  font-size: 14.5px;
  font-weight: 600;
  color: var(--tnzi-base-text);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.t-entity-card__tags {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  flex: 0 1 auto;
  min-width: 0;
}
.t-entity-card__facts {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 6px 16px;
  margin: 10px 0 0;
  font-size: 12.5px;
}
.t-entity-card__facts :deep(dt),
.t-entity-card__fact-label {
  margin: 0;
  color: var(--tnzi-base-text-muted);
}
.t-entity-card__facts :deep(dd),
.t-entity-card__fact-value {
  margin: 0;
  min-width: 0;
  color: var(--tnzi-base-text);
  font-variant-numeric: tabular-nums;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-entity-card__fact-value--primary { color: var(--tnzi-primary-text, var(--tnzi-primary)); }
.t-entity-card__fact-value--info { color: var(--tnzi-info-text, var(--tnzi-info)); }
.t-entity-card__fact-value--success { color: var(--tnzi-success-text, var(--tnzi-success)); }
.t-entity-card__fact-value--warning { color: var(--tnzi-warning-text, var(--tnzi-warning)); }
.t-entity-card__fact-value--error { color: var(--tnzi-error-text, var(--tnzi-error)); }
/* Right-aligned action footer. The `@click.stop` lives on this element so the
   buttons inside still receive the event (bubble reaches them first) while the
   card's own click handler is shielded. */
.t-entity-card__actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 8px;
  margin-top: 12px;
}
</style>
