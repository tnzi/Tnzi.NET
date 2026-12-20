<script setup lang="ts">
/**
 * TMenuSubmenu - an entry of a `TContextMenu` that opens a submenu of its own
 * entries: the account menu's submenu (the language switch in `TUserMenu`),
 * for a menu written as `TMenuItem`s.
 *
 * ```vue
 * <TContextMenu ref="menu">
 *   <template #default="{ close }">
 *     <TMenuItem icon="lucide:pencil" @click="rename(); close()">Rename</TMenuItem>
 *     <TMenuSubmenu label="Move to">
 *       <TMenuItem v-for="f in folders" :key="f.id" @click="move(f); close()">{{ f.name }}</TMenuItem>
 *     </TMenuSubmenu>
 *   </template>
 * </TContextMenu>
 * ```
 *
 * With a mouse the submenu flies out beside the menu: resting the pointer on
 * the entry opens it, and so does a click; the pointer may cut diagonally
 * across other rows into it, and it closes a moment after the pointer has
 * left both. With a finger or on a narrow screen it opens in the menu's place,
 * under a back row. From the keyboard Right, Enter or Space open it and focus
 * its first entry (its checked one, if any); Up / Down move within it; Left or
 * Escape close it and focus the entry again. One level deep.
 *
 * The entry carries `data-menu-submenu-trigger` (its `id`), the submenu's
 * entries sit in an element with `data-menu-submenu-panel` (the same id), and
 * the back row has `data-menu-submenu-back`. Other attributes (a `data-*` of
 * the page's own, a `class`) go on the entry.
 */
import { computed, inject, useId } from 'vue'
import { Icon } from '@iconify/vue'
import TMenuItem from './TMenuItem.vue'
import TMenuPanel from './TMenuPanel.vue'
import { MENU_SUBMENU_HOST } from './menu-submenu'
import { formatAiMessage } from '../../i18n/format'
import { useControlsText } from '../controls/controls-text'

const props = withDefaults(
  defineProps<{
    /** The entry's label, and the submenu's name. */
    label: string
    icon?: string
    /** Read-only text pinned right, e.g. the current choice. */
    value?: string
    disabled?: boolean
    /** Names the submenu in `data-menu-submenu-trigger` / `-panel`; by default a generated one. */
    id?: string
  }>(),
  { icon: '', value: '', disabled: false, id: '' },
)

defineSlots<{ default?: () => unknown }>()

/* The page's attributes belong on the entry, not on the wrapper around it and its submenu. */
defineOptions({ inheritAttrs: false })

const host = inject(MENU_SUBMENU_HOST, null)
if (!host) throw new Error('TMenuSubmenu must be placed inside a TContextMenu.')

const text = useControlsText()
const generatedId = useId()
const submenuId = computed(() => props.id || `submenu-${generatedId}`)
const domId = computed(() => `t-menu-submenu-${submenuId.value}`)
const flownOut = computed(() => host.flyoutId.value === submenuId.value)
const drilled = computed(() => host.drilledId.value === submenuId.value)

/** A click from a key (Enter / Space on a button) has no pointer position. */
const fromKeyboard = (event: MouseEvent): boolean => event.detail === 0

function onClick(event: MouseEvent): void {
  if (props.disabled) return
  host!.activate(submenuId.value, fromKeyboard(event))
}

/* One fly-out is open at a time; a closing one leaves the host's element alone
   unless it is still its own. */
let registered: HTMLElement | null = null
function registerPanel(component: unknown): void {
  const el = ((component as { $el?: unknown } | null)?.$el ?? null) as HTMLElement | null
  if (el) {
    registered = el
    host!.setPanel(el)
  } else if (registered) {
    host!.clearPanel(registered)
    registered = null
  }
}
</script>

<template>
  <div class="t-menu-submenu" :class="{ 't-menu-submenu--drilled': drilled }" :data-menu-submenu="submenuId">
    <template v-if="drilled">
      <button
        type="button"
        role="menuitem"
        class="t-popover-menu__item"
        data-menu-submenu-back
        :aria-label="formatAiMessage(text.backTo, { label })"
        @click="host.closeSubmenu(true)"
      >
        <Icon icon="lucide:chevron-left" aria-hidden="true" />
        <span class="t-menu-submenu__back-label">{{ label }}</span>
      </button>
      <div class="t-popover-menu__sep" role="separator" />
      <div class="t-menu-submenu__level" role="group" :aria-label="label" :data-menu-submenu-panel="submenuId">
        <slot />
      </div>
    </template>
    <template v-else>
      <TMenuItem
        v-bind="$attrs"
        :icon="icon"
        :value="value"
        :disabled="disabled"
        :class="{ 't-menu-submenu__trigger--open': flownOut }"
        aria-haspopup="menu"
        :aria-expanded="flownOut"
        :aria-controls="flownOut ? domId : undefined"
        :data-menu-submenu-trigger="submenuId"
        @click="onClick"
        @pointerenter="host.onRowEnter(disabled ? null : submenuId, $event)"
        @pointerleave="host.onRowLeave(submenuId, $event)"
      >
        {{ label }}
        <template #trailing>
          <Icon icon="lucide:chevron-right" class="t-menu-submenu__chevron" aria-hidden="true" />
        </template>
      </TMenuItem>
      <!-- A child of the menu in the DOM, so the pointer moving into it never
           leaves the menu and a click in it is the menu's; `position: fixed`
           puts it beside the menu on screen. -->
      <TMenuPanel
        v-if="flownOut"
        :id="domId"
        :ref="registerPanel"
        class="t-menu-submenu__flyout t-ai-scroll"
        :class="{ 't-menu-submenu__flyout--placing': !host.flyoutPlaced.value }"
        :keyboard="false"
        :aria-label="label"
        :data-menu-submenu-panel="submenuId"
        @pointerenter="host.onFlyoutEnter"
      >
        <slot />
      </TMenuPanel>
    </template>
  </div>
</template>

<style scoped>
/* Its entries sit in the menu's column as if they were the menu's own. */
.t-menu-submenu,
.t-menu-submenu__level {
  display: contents;
}
/* The entry whose fly-out is open keeps the hover fill, so the fly-out reads
   as coming out of it while the pointer is over the fly-out. */
.t-menu-submenu__trigger--open.t-popover-menu__item {
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-menu-submenu__chevron {
  color: var(--tnzi-ai-text-tertiary, #9a9a9a);
}
.t-menu-submenu__back-label {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
/* The fly-out: the menu's surface (TMenuPanel) on the same popover layer,
   fixed and placed by script (`menu-flyout.ts`). */
.t-menu-submenu__flyout {
  position: fixed;
  top: 0;
  left: 0;
  z-index: var(--tnzi-ai-z-popover, 2000);
  min-width: 200px;
  max-width: 300px;
  max-height: calc(100vh - 16px);
  overflow-y: auto;
  pointer-events: auto;
}
.t-menu-submenu__flyout--placing {
  visibility: hidden;
}
</style>
