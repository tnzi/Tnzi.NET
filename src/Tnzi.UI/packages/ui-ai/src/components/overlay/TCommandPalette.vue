<script setup lang="ts">
/**
 * @experimental
 * TCommandPalette - Cmd+K-style action launcher modal.
 *
 * Consumer supplies an action list and v-model:open. Internally uses
 * useCommandPalette for filter/navigation state. Teleported to body.
 */
import { useConfigScopeAttrs } from '../../headless/control-config'
import { computed, onMounted, onBeforeUnmount, ref, watch, toRef } from 'vue'
import { Icon } from '@iconify/vue'
import { useFocusTrap } from '@tnzi/ui/headless'
import { isImeComposing } from '@tnzi/core/utils'
import { useCommandPalette, type CommandAction } from '../../headless/useCommandPalette'
import { useBodyScrollLock } from '../../headless/useBodyScrollLock'
import { useDialogLayer } from './layers'
import { useAiI18n } from '../../i18n/index'

const props = withDefaults(
  defineProps<{
    modelValue: boolean
    actions: readonly CommandAction[]
    /** Search box placeholder. Defaults to the current locale's. */
    placeholder?: string
    hotkey?: readonly string[] | null
    maxResults?: number
  }>(),
  {
    hotkey: () => ['mod', 'k'],
    maxResults: 50,
  },
)

const emit = defineEmits<{
  'update:modelValue': [open: boolean]
}>()

const t = useAiI18n()
const placeholderText = computed(() => props.placeholder ?? t.value.palette.placeholder)

const actionsRef = toRef(() => props.actions as readonly CommandAction[])
const palette = useCommandPalette({ actions: actionsRef, maxResults: props.maxResults })
const inputEl = ref<HTMLInputElement | null>(null)
const dialogEl = ref<HTMLElement | null>(null)

/* Without a trap, Tab walks straight out of an `aria-modal` dialog into the
   page behind it and focus never comes back on close. useFocusTrap keeps Tab
   inside `dialogEl`, moves focus to the search input on open, and restores the
   previously focused element on close. It also owns Escape. */
useFocusTrap(dialogEl, () => palette.open.value, {
  onEscape: () => palette.hide(),
  initialFocus: () => inputEl.value,
})

useBodyScrollLock(() => palette.open.value)

/* On the dialog layer, above any dialog open under it (`TDialog` included). */
const zIndex = useDialogLayer(() => palette.open.value)

watch(
  () => props.modelValue,
  (next) => {
    if (next) palette.show()
    else palette.hide()
  },
  { immediate: true },
)

watch(palette.open, (val) => {
  if (val !== props.modelValue) emit('update:modelValue', val)
})

function isHotkey(event: KeyboardEvent): boolean {
  if (!props.hotkey || props.hotkey.length === 0) return false
  const needsMod = props.hotkey.includes('mod') || props.hotkey.includes('cmd') || props.hotkey.includes('ctrl')
  const hasMod = event.metaKey || event.ctrlKey
  if (needsMod && !hasMod) return false
  const keyToken = props.hotkey.find((t) => !['mod', 'cmd', 'ctrl', 'shift', 'alt'].includes(t))
  return keyToken ? event.key.toLowerCase() === keyToken.toLowerCase() : false
}

function onKeydown(event: KeyboardEvent): void {
  if (isHotkey(event)) {
    event.preventDefault()
    palette.toggle()
    return
  }
  if (!palette.open.value) return
  // While an IME is composing in the search box, the arrows walk its candidate
  // list and Enter commits one: neither is a move or a pick here.
  if (isImeComposing(event)) return
  // Escape is handled by useFocusTrap's onEscape.
  if (event.key === 'ArrowDown') {
    event.preventDefault()
    palette.moveDown()
  } else if (event.key === 'ArrowUp') {
    event.preventDefault()
    palette.moveUp()
  } else if (event.key === 'Enter') {
    event.preventDefault()
    void palette.activate()
  }
}

onMounted(() => {
  window.addEventListener('keydown', onKeydown)
})
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
})

/* Teleported out of its TConfigProvider: carry its theme and size along. */
const scopeAttrs = useConfigScopeAttrs()
</script>

<template>
  <Teleport to="body">
    <transition name="t-cmdk-fade">
      <div
        v-if="palette.open.value"
        class="t-cmdk-backdrop t-dialog-backdrop t-ai-scroll-scope"
        :style="[{ zIndex }, scopeAttrs.style]"
        role="dialog"
        aria-modal="true"
        :aria-label="t.sidebar.commandPalette"
        @click.self="palette.hide()"
       :class="scopeAttrs.class" :data-tnzi-ai-theme="scopeAttrs['data-tnzi-ai-theme']" :data-tnzi-ai-unthemed="scopeAttrs['data-tnzi-ai-unthemed']">
        <div ref="dialogEl" class="t-cmdk">
          <div class="t-cmdk__input-row">
            <Icon icon="lucide:search" class="t-cmdk__icon" />
            <input
              ref="inputEl"
              v-model="palette.query.value"
              type="text"
              class="t-cmdk__input"
              :placeholder="placeholderText"
              autocomplete="off"
              spellcheck="false"
            />
            <kbd class="t-cmdk__hint">{{ t.palette.escHint }}</kbd>
            <button
              type="button"
              class="t-cmdk__close t-dialog__close"
              :aria-label="t.common.close"
              @click="palette.hide()"
            >
              <Icon icon="lucide:x" />
            </button>
          </div>

          <div class="t-cmdk__results t-ai-scroll" role="listbox">
            <div
              v-for="(action, idx) in palette.results.value"
              :key="action.id"
              class="t-cmdk__item"
              :class="{ 't-cmdk__item--active': idx === palette.highlightedIndex.value }"
              role="option"
              :aria-selected="idx === palette.highlightedIndex.value"
              @click="palette.highlightedIndex.value = idx; palette.activate()"
              @mouseenter="palette.highlightedIndex.value = idx"
            >
              <Icon v-if="action.icon" :icon="action.icon" class="t-cmdk__item-icon" />
              <div class="t-cmdk__item-body">
                <div class="t-cmdk__item-label">{{ action.label }}</div>
                <div v-if="action.description" class="t-cmdk__item-desc">{{ action.description }}</div>
              </div>
              <div v-if="action.category" class="t-cmdk__item-category">{{ action.category }}</div>
            </div>
            <div v-if="palette.results.value.length === 0" class="t-cmdk__empty">
              {{ t.palette.noResults }}
            </div>
          </div>
        </div>
      </div>
    </transition>
  </Teleport>
</template>

<style scoped>
/* The shared `.t-dialog-backdrop` covers the whole viewport and dims it; the
   palette is placed below the page's top inset (`--tnzi-overlay-inset-top`, a
   frameless window's title bar), like the content of every overlay of this
   package. */
.t-cmdk-backdrop {
  display: flex;
  align-items: flex-start;
  justify-content: center;
  padding-top: calc(var(--tnzi-overlay-inset-top, 0px) + 15vh);
}
.t-cmdk {
  width: min(650px, 92vw);
  background: var(--tnzi-ai-surface, #fff);
  color: var(--tnzi-ai-text, inherit);
  border: 1px solid rgba(0, 0, 0, 0.08);
  border-radius: var(--tnzi-ai-radius-modal);
  box-shadow: var(--tnzi-ai-shadow-lg);
  overflow: hidden;
}
.t-cmdk__input-row {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 16px 20px;
  border-bottom: 1px solid var(--tnzi-ai-divider, #ebebeb);
}
.t-cmdk__icon {
  font-size: var(--tnzi-ai-control-icon-size-lg);
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
}
.t-cmdk__input {
  flex: 1;
  border: none;
  outline: none;
  background: transparent;
  font-family: inherit;
  font-size: var(--tnzi-ai-font-size-lg);
  color: var(--tnzi-ai-text, inherit);
}
.t-cmdk__input::placeholder {
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
}
.t-cmdk__hint {
  font-size: var(--tnzi-ai-font-size-2xs);
  padding: 2px 6px;
  border: 1px solid var(--tnzi-ai-border, rgba(0, 0, 0, 0.08));
  border-radius: var(--tnzi-ai-radius-inner);
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  font-family: var(--tnzi-ai-font-mono, monospace);
}
/* The close button is the shared `.t-dialog__close`; it sits in the input row
   rather than in a corner, so it pulls the row's right padding in. */
.t-cmdk__close {
  margin-right: -6px;
}
.t-cmdk__results {
  max-height: 440px;
  overflow-y: auto;
  position: relative;
  padding: 8px;
}
.t-cmdk__item {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 12px;
  border-radius: var(--tnzi-ai-control-radius-lg);
  cursor: pointer;
}
.t-cmdk__item:hover {
  background: var(--tnzi-ai-hover, rgba(0, 0, 0, 0.04));
}
.t-cmdk__item--active,
.t-cmdk__item--active:hover {
  background: var(--tnzi-ai-selected, rgba(0, 0, 0, 0.08));
}
.t-cmdk__item-icon {
  font-size: var(--tnzi-ai-control-icon-size-lg);
  color: var(--tnzi-ai-text-secondary, rgba(0, 0, 0, 0.55));
  flex-shrink: 0;
}
.t-cmdk__item-body { flex: 1; min-width: 0; }
.t-cmdk__item-label {
  font-weight: 500;
  font-size: var(--tnzi-ai-font-size-md);
  color: var(--tnzi-ai-text, #000);
}
.t-cmdk__item-desc {
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-secondary, rgba(0, 0, 0, 0.55));
  margin-top: 2px;
}
.t-cmdk__item-category {
  font-size: var(--tnzi-ai-font-size-2xs);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  flex-shrink: 0;
}
.t-cmdk__empty {
  padding: 32px;
  text-align: center;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-cmdk-fade-enter-active,
.t-cmdk-fade-leave-active { transition: opacity 120ms ease; }
.t-cmdk-fade-enter-from,
.t-cmdk-fade-leave-to { opacity: 0; }
</style>
