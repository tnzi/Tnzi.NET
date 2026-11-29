<script setup lang="ts">
/**
 * TBreadcrumb - where a page sits: a path of places, the last one the current
 * page (a folder in the cloud files: Files › Projects › 2026 › Reports).
 *
 * `items` are `{ label, key?, href?, icon? }`, outermost first. Every item but
 * the last is a target: a link when it has an `href`, otherwise a button; each
 * emits `navigate` with the item and its index (a page that moves without a
 * page load calls `event.preventDefault()` on a link's click and moves itself).
 * The last item is the current page (`aria-current="page"`), not a target.
 *
 * A path longer than `maxItems` (default 4) keeps the first item and the last
 * `maxItems - 2`, and folds the middle into a "…" button that opens them as a
 * menu. Each label is cut with an ellipsis rather than wrapping the row.
 * `size` is a tier (the items' height and type; its scope's when unset).
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import TIconButton from './TIconButton.vue'
import TDropdownMenu from '../overlay/TDropdownMenu.vue'
import TMenuItem from '../overlay/TMenuItem.vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { useControlsText } from './controls-text'

export interface BreadcrumbItem {
  label: string
  key?: string
  href?: string
  icon?: string
}

const props = withDefaults(
  defineProps<{
    items: readonly BreadcrumbItem[]
    maxItems?: number
    size?: ControlSize
  }>(),
  { maxItems: 4, size: undefined },
)

const emit = defineEmits<{ navigate: [item: BreadcrumbItem, index: number, event: MouseEvent | null] }>()

const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)

interface Shown {
  item: BreadcrumbItem
  index: number
}

const folded = computed<Shown[]>(() => {
  const max = Math.max(3, props.maxItems)
  if (props.items.length <= max) return []
  return props.items.slice(1, props.items.length - (max - 2)).map((item, i) => ({ item, index: i + 1 }))
})
const head = computed<Shown[]>(() =>
  folded.value.length ? [{ item: props.items[0]!, index: 0 }] : props.items.map((item, index) => ({ item, index })),
)
const tail = computed<Shown[]>(() => {
  if (!folded.value.length) return []
  const start = props.items.length - (Math.max(3, props.maxItems) - 2)
  return props.items.slice(start).map((item, i) => ({ item, index: start + i }))
})
const lastIndex = computed(() => props.items.length - 1)
const keyOf = (shown: Shown) => shown.item.key ?? `${shown.index}:${shown.item.label}`

function go(shown: Shown, event: MouseEvent | null): void {
  emit('navigate', shown.item, shown.index, event)
}
</script>

<template>
  <nav class="t-breadcrumb t-sized" :data-size="resolvedSize" :aria-label="words.breadcrumb" data-breadcrumb>
    <ol class="t-breadcrumb__list">
      <template v-for="(shown, i) in head" :key="keyOf(shown)">
        <li v-if="i > 0" class="t-breadcrumb__sep" aria-hidden="true"><Icon icon="lucide:chevron-right" /></li>
        <li class="t-breadcrumb__item">
          <span v-if="shown.index === lastIndex" class="t-breadcrumb__current" aria-current="page">
            <Icon v-if="shown.item.icon" :icon="shown.item.icon" aria-hidden="true" />
            <span class="t-breadcrumb__label">{{ shown.item.label }}</span>
          </span>
          <component
            :is="shown.item.href ? 'a' : 'button'"
            v-else
            :href="shown.item.href"
            :type="shown.item.href ? undefined : 'button'"
            class="t-breadcrumb__link"
            :title="shown.item.label"
            data-breadcrumb-link
            @click="go(shown, $event)"
          >
            <Icon v-if="shown.item.icon" :icon="shown.item.icon" aria-hidden="true" />
            <span class="t-breadcrumb__label">{{ shown.item.label }}</span>
          </component>
        </li>
      </template>

      <template v-if="folded.length">
        <li class="t-breadcrumb__sep" aria-hidden="true"><Icon icon="lucide:chevron-right" /></li>
        <li class="t-breadcrumb__item">
          <TDropdownMenu align="left" width="md">
            <template #trigger="{ toggle, attrs }">
              <TIconButton v-bind="attrs" icon="lucide:ellipsis" :label="words.showPath" :size="resolvedSize" data-breadcrumb-more @click="toggle" />
            </template>
            <template #default="{ close }">
              <TMenuItem
                v-for="shown in folded"
                :key="keyOf(shown)"
                :icon="shown.item.icon || 'lucide:folder'"
                data-breadcrumb-folded
                @click="go(shown, null); close()"
              >
                {{ shown.item.label }}
              </TMenuItem>
            </template>
          </TDropdownMenu>
        </li>
        <template v-for="shown in tail" :key="keyOf(shown)">
          <li class="t-breadcrumb__sep" aria-hidden="true"><Icon icon="lucide:chevron-right" /></li>
          <li class="t-breadcrumb__item">
            <span v-if="shown.index === lastIndex" class="t-breadcrumb__current" aria-current="page">
              <Icon v-if="shown.item.icon" :icon="shown.item.icon" aria-hidden="true" />
              <span class="t-breadcrumb__label">{{ shown.item.label }}</span>
            </span>
            <component
              :is="shown.item.href ? 'a' : 'button'"
              v-else
              :href="shown.item.href"
              :type="shown.item.href ? undefined : 'button'"
              class="t-breadcrumb__link"
              :title="shown.item.label"
              data-breadcrumb-link
              @click="go(shown, $event)"
            >
              <Icon v-if="shown.item.icon" :icon="shown.item.icon" aria-hidden="true" />
              <span class="t-breadcrumb__label">{{ shown.item.label }}</span>
            </component>
          </li>
        </template>
      </template>
    </ol>
  </nav>
</template>

<style scoped>
.t-breadcrumb {
  min-width: 0;
  font-size: var(--_fs);
}
.t-breadcrumb__list {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-space-3xs);
  min-width: 0;
  margin: 0;
  padding: 0;
  list-style: none;
}
.t-breadcrumb__item {
  display: flex;
  min-width: 0;
}
.t-breadcrumb__item:last-child {
  flex: 0 1 auto;
}
.t-breadcrumb__sep {
  display: inline-flex;
  flex: none;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-control-icon-size-tiny);
}
.t-breadcrumb__link,
.t-breadcrumb__current {
  display: inline-flex;
  align-items: center;
  gap: var(--_gap);
  min-width: 0;
  max-width: 16em;
  height: var(--_h);
  padding: 0 var(--tnzi-ai-space-xs);
  border-radius: var(--_radius);
  font-size: inherit;
}
.t-breadcrumb__link {
  border: none;
  background: none;
  color: var(--tnzi-ai-text-secondary);
  font-family: inherit;
  text-decoration: none;
  cursor: pointer;
}
.t-breadcrumb__link:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-breadcrumb__link:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset-inset);
}
.t-breadcrumb__current {
  color: var(--tnzi-ai-text);
  font-weight: var(--tnzi-ai-font-weight-control);
}
.t-breadcrumb__link .iconify,
.t-breadcrumb__current .iconify {
  flex: none;
  font-size: var(--_icon);
}
.t-breadcrumb__label {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
