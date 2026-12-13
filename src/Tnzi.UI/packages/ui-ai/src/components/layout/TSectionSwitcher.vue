<script setup lang="ts">
/**
 * TSectionSwitcher - a narrow section page's section list, folded into a
 * button at the start of the open section's toolbar: the open section's icon
 * and name, a chevron, and the sections in their groups in the menu it opens.
 *
 * `TContentPage` draws it by itself inside a narrow `TSectionPage`; a page does
 * not place it. Reads the page through `useSectionPage()`.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import TDropdownMenu from '../overlay/TDropdownMenu.vue'
import TMenuItem from '../overlay/TMenuItem.vue'
import { hasSectionBadge, useSectionPage, type SectionPageSection } from '../../headless/section-page'

const page = useSectionPage()

/* A badge anywhere in the list shows as a dot on the button, so a count is not hidden behind it. */
const waiting = computed(() => {
  if (!page) return null
  const others = page.sections.value.filter((s) => s.id !== page.active.value?.id && hasSectionBadge(s))
  if (others.length === 0) return null
  return others.some((s) => s.badgeTone === 'danger') ? 'danger' : others.some((s) => s.badgeTone === 'warning') ? 'warning' : 'neutral'
})

function pick(section: SectionPageSection, close: () => void): void {
  close()
  page?.select(section.id)
}
</script>

<template>
  <TDropdownMenu v-if="page" align="left" width="md" class="t-section-switcher" data-section-switcher>
    <template #trigger="{ toggle, attrs }">
      <button
        v-bind="attrs"
        type="button"
        class="t-section-switcher__button"
        :aria-label="`${page.label.value}: ${page.active.value?.label ?? ''}`"
        @click="toggle"
      >
        <Icon v-if="page.active.value?.icon" :icon="page.active.value.icon" class="t-section-switcher__icon" aria-hidden="true" />
        <span class="t-section-switcher__label">{{ page.active.value?.label }}</span>
        <span v-if="waiting" class="t-section-switcher__dot" :class="`t-section-switcher__dot--${waiting}`" aria-hidden="true" />
        <Icon icon="lucide:chevron-down" class="t-section-switcher__chevron" aria-hidden="true" />
      </button>
    </template>
    <template #default="{ close }">
      <template v-for="group in page.groups.value" :key="group.key">
        <div v-if="group.label" class="t-section-switcher__group" role="presentation">{{ group.label }}</div>
        <TMenuItem
          v-for="section in group.sections"
          :key="section.id"
          :icon="section.icon"
          :checked="section.id === page.active.value?.id"
          :data-section-id="section.id"
          @click="pick(section, close)"
        >
          {{ section.label }}
          <template v-if="hasSectionBadge(section)" #trailing>
            <span class="t-section-switcher__badge" :class="section.badgeTone ? `t-section-switcher__badge--${section.badgeTone}` : null">
              <span aria-hidden="true">{{ section.badge }}</span>
              <span v-if="section.badgeLabel" class="sr-only">{{ section.badgeLabel }}</span>
            </span>
          </template>
        </TMenuItem>
      </template>
    </template>
  </TDropdownMenu>
</template>

<style scoped>
.t-section-switcher__button {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  max-width: 100%;
  height: var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm));
  padding: 0 8px;
  box-sizing: border-box;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-fill-ghost, transparent);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 500;
  cursor: pointer;
}
.t-section-switcher__button:hover {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-section-switcher__button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 1px;
}
.t-section-switcher__icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-section-switcher__label {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-section-switcher__chevron {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  color: var(--tnzi-ai-text-tertiary);
}
.t-section-switcher__dot {
  flex: none;
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--tnzi-ai-text-tertiary);
}
.t-section-switcher__dot--warning { background: var(--tnzi-ai-badge-warning); }
.t-section-switcher__dot--danger { background: var(--tnzi-ai-badge-danger); }
.t-section-switcher__group {
  padding: 8px 10px 2px;
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 500;
  color: var(--tnzi-ai-text-tertiary);
}
.t-section-switcher__group:first-child {
  padding-top: 4px;
}
.t-section-switcher__badge {
  position: relative;
  font-size: var(--tnzi-ai-font-size-2xs);
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
.t-section-switcher__badge--warning,
.t-section-switcher__badge--danger {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  box-sizing: border-box;
  border-radius: var(--tnzi-ai-radius-pill);
  font-weight: 600;
  line-height: 1;
}
.t-section-switcher__badge--warning {
  background: var(--tnzi-ai-badge-warning);
  color: var(--tnzi-ai-on-badge-warning);
}
.t-section-switcher__badge--danger {
  background: var(--tnzi-ai-badge-danger);
  color: var(--tnzi-ai-on-badge-danger);
}
</style>
