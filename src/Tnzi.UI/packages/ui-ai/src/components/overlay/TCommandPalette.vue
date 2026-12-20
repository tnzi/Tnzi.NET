<script setup lang="ts">
/**
 * @experimental
 * TCommandPalette - Cmd+K-style action launcher modal.
 *
 * The page supplies the actions and `v-model` (open). Internally uses
 * useCommandPalette for filter/navigation state. Teleported to body.
 *
 * - Sections: actions are listed under their `category` as a heading,
 *   in `categoryOrder` (the rest in the order they first appear); actions
 *   without one come first, unheaded.
 * - Matching: every word of the query, anywhere in the label, category,
 *   `keywords` (pinyin for a Chinese label, given by the page) or description;
 *   `matcher` replaces it.
 * - Async: `sources` are searched as the person types (debounced, a newer
 *   query aborts the older call), their results under their category, with
 *   a spinner while any is out; `update:query` reports the query for a page
 *   that searches by itself and passes `actions` back.
 * - Empty search: the `pinned` group first ("Needs you", up to 6 rows,
 *   numbered: Alt+1 to Alt+6 run them, Ctrl+1 to Ctrl+6 (⌘ on a Mac) with
 *   `desktopClient`), then the latest actions run (`recentStorageKey`), then
 *   `emptyActions` (or every action, up to `maxResults`).
 * - Ranking: `scoreCommand` (tier of the worst word, label over evidence,
 *   `lastUsedAt`, then the given order); the words found are marked in the
 *   label and description.
 * - The listing holds still while open (see `useCommandPalette`): listed rows
 *   keep their place and refresh their icon, label and description; rows that
 *   arrive later (an empty search's lists loading) join the end of their
 *   section, and the highlighted row stays highlighted.
 * - `createFromQuery`: a last row made from what was typed; Enter alone never
 *   runs it while nothing else matches, the arrows or a click do.
 * - A `muted` action is drawn in the tertiary text colour (a file the
 *   repository ignores); it is matched and ranked as any other.
 * - Several palettes may be mounted on one page, each with its own hotkey
 *   (Mod+K, Mod+P): one is open at a time, opening one closes the others.
 * - A row's `shortcut` is drawn as key caps; the highlighted row stays in view
 *   as the arrows move it.
 * - Scopes: Tab on an empty query lists the palette's groups (categories)
 *   and the page's `scopes`; the arrows and Enter pick one, Escape goes back
 *   to the results, typing filters the list. Each pick is a chip in the input
 *   row that narrows every row (groups OR groups, scopes OR scopes, the two
 *   kinds AND); Backspace on an empty query removes the last chip. Chips last
 *   until the palette closes. With text in the query Tab moves focus as before.
 * - The hotkey (`['mod', 'k']`: ⌘K on a Mac, Ctrl+K elsewhere, exactly those
 *   modifiers) toggles it; `hotkeyFilter(event)` returning false lets the key
 *   through (a terminal that wants Ctrl+K). `hotkey: null` turns it off.
 */
import { useConfigScopeAttrs } from '../../headless/control-config'
import { computed, nextTick, onMounted, onBeforeUnmount, ref, watch, toRef, useId } from 'vue'
import { Icon } from '@iconify/vue'
import { useFocusTrap } from '@tnzi/ui/headless'
import { isImeComposing } from '@tnzi/core/utils'
import {
  useCommandPalette,
  type CommandAction,
  type CommandMatcher,
  type CommandSource,
  type CommandPinnedGroup,
  type CommandCreateFromQuery,
  type CommandScope,
  type CommandScopeMatcher,
  commandHighlights,
  COMMAND_PINNED_MAX,
} from '../../headless/useCommandPalette'
import { highlightSegments, type TextSegment } from '../../headless/text-match'
import { isMacPlatform, matchesHotkey } from '../../headless/hotkey'
import TKbd from '../controls/TKbd.vue'
import TStateView from '../controls/TStateView.vue'
import { useBodyScrollLock } from '../../headless/useBodyScrollLock'
import { useDialogLayer } from './layers'
import { claimPalette } from './palette-registry'
import { formatAiMessage, useAiI18n } from '../../i18n/index'

const props = withDefaults(
  defineProps<{
    modelValue: boolean
    actions: readonly CommandAction[]
    /** Search box placeholder. Defaults to the current locale's. */
    placeholder?: string
    hotkey?: readonly string[] | null
    /** Return false to let the hotkey through (focus in a terminal or an editor that uses it). */
    hotkeyFilter?: (event: KeyboardEvent) => boolean
    maxResults?: number
    /** Searched as the person types; results under the source's category. */
    sources?: readonly CommandSource[]
    /** Section order by category. */
    categoryOrder?: readonly string[]
    /** What an empty search lists instead of every action. */
    emptyActions?: readonly CommandAction[]
    /** Remember the actions run, under this key, and list them first on an empty search. */
    recentStorageKey?: string | null
    /** Replaces the built-in matching (0 hides an action). */
    matcher?: CommandMatcher
    /** The section an empty search leads with, numbered 1 to 6. */
    pinned?: CommandPinnedGroup | null
    /** A last row made from a non-empty query. */
    createFromQuery?: CommandCreateFromQuery | null
    /** What the palette lists from; a change re-sorts the listing as a new query does. */
    scope?: unknown
    /** The host is a desktop client: the pinned rows open with Ctrl+1 to Ctrl+6 (⌘ on a Mac) instead of Alt+1 to Alt+6. */
    desktopClient?: boolean
    /** What Tab on an empty query offers to narrow the listing to, beside the groups (a project). */
    scopes?: readonly CommandScope[]
    /** Whether an action belongs to a scope; by default its `scopeIds` list the scope's id. */
    scopeMatcher?: CommandScopeMatcher
    /** Offer the groups (categories) as scopes too. */
    groupScopes?: boolean
  }>(),
  {
    placeholder: undefined,
    hotkey: () => ['mod', 'k'],
    hotkeyFilter: undefined,
    maxResults: 50,
    sources: undefined,
    categoryOrder: undefined,
    emptyActions: undefined,
    recentStorageKey: null,
    matcher: undefined,
    pinned: null,
    createFromQuery: null,
    scope: undefined,
    desktopClient: false,
    scopes: undefined,
    scopeMatcher: undefined,
    groupScopes: true,
  },
)

const emit = defineEmits<{
  'update:modelValue': [open: boolean]
  /** The query as typed, for a page that searches by itself. */
  'update:query': [query: string]
}>()

const t = useAiI18n()
const placeholderText = computed(() => props.placeholder ?? t.value.palette.placeholder)

const actionsRef = toRef(() => props.actions as readonly CommandAction[])
const palette = useCommandPalette({
  actions: actionsRef,
  maxResults: props.maxResults,
  sources: toRef(() => props.sources),
  categoryOrder: toRef(() => props.categoryOrder),
  emptyActions: toRef(() => props.emptyActions),
  matcher: props.matcher,
  recentStorageKey: props.recentStorageKey,
  recentLabel: toRef(() => t.value.palette.recent),
  pinned: toRef(() => props.pinned),
  createFromQuery: toRef(() => props.createFromQuery),
  scope: toRef(() => props.scope),
  scopes: toRef(() => props.scopes),
  scopeMatcher: props.scopeMatcher,
  groupScopes: toRef(() => props.groupScopes),
})

/* The search box types into the scope list's filter while that list shows. */
const inputText = computed({
  get: () => (palette.scopePickerOpen.value ? palette.scopeQuery.value : palette.query.value),
  set: (value: string) => {
    if (palette.scopePickerOpen.value) palette.scopeQuery.value = value
    else palette.query.value = value
  },
})
const inputPlaceholder = computed(() => (palette.scopePickerOpen.value ? t.value.palette.scopePlaceholder : placeholderText.value))

/* The pinned rows' number keys: Alt+n in a browser (Ctrl+n switches its tabs), Mod+n in a desktop client. */
const numberModifier = computed(() => (props.desktopClient ? 'mod' : 'alt'))
const numberKeys = (n: number): string[] => [props.desktopClient ? 'Mod' : 'Alt', String(n)]
const ariaNumberKeys = (n: number): string => `${props.desktopClient ? (isMacPlatform() ? 'Meta' : 'Control') : 'Alt'}+${n}`

function pinnedNumberPressed(event: KeyboardEvent): number {
  for (let n = 1; n <= Math.min(COMMAND_PINNED_MAX, palette.pinnedCount.value); n += 1) {
    if (matchesHotkey(event, [numberModifier.value, String(n)])) return n
  }
  return 0
}

/* The words found, marked in the label and the description. */
const highlights = computed(() => {
  const q = palette.query.value.trim()
  const out = new Map<string, { label: TextSegment[]; description: TextSegment[] }>()
  for (const action of palette.results.value) {
    const ranges = q ? commandHighlights(action, q) : { label: [], description: [] }
    out.set(action.id, {
      label: highlightSegments(action.label, ranges.label),
      description: action.description ? highlightSegments(action.description, ranges.description) : [],
    })
  }
  return out
})

function isActive(index: number): boolean {
  return index === palette.highlightedIndex.value
}

defineExpose({
  /** Takes the listing again from the current data (it otherwise holds still while open). */
  refresh: palette.refresh,
})
watch(palette.query, (q) => emit('update:query', q))

const listId = useId()
const optionId = (index: number) => `${listId}-${index}`
const scopeListId = useId()
const scopeOptionId = (index: number) => `${scopeListId}-${index}`
const activeDescendant = computed(() => {
  if (palette.scopePickerOpen.value) return palette.scopeResults.value.length ? scopeOptionId(palette.scopeHighlightedIndex.value) : undefined
  return palette.results.value.length && palette.highlightedIndex.value >= 0 ? optionId(palette.highlightedIndex.value) : undefined
})
const resultsEl = ref<HTMLElement | null>(null)
/* The highlighted row stays in view as the keys move it. */
watch(palette.highlightedIndex, (index) => {
  void nextTick(() => {
    resultsEl.value?.querySelector<HTMLElement>(`[data-cmdk-index="${index}"]`)?.scrollIntoView?.({ block: 'nearest' })
  })
})
const inputEl = ref<HTMLInputElement | null>(null)
const dialogEl = ref<HTMLElement | null>(null)

/* Without a trap, Tab walks straight out of an `aria-modal` dialog into the
   page behind it and focus never comes back on close. useFocusTrap keeps Tab
   inside `dialogEl`, moves focus to the search input on open, and restores the
   previously focused element on close. It also owns Escape. */
useFocusTrap(dialogEl, () => palette.open.value, {
  /* From the scope list, Escape goes back to the results; otherwise it closes. */
  onEscape: () => (palette.scopePickerOpen.value ? palette.closeScopePicker() : palette.hide()),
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

/* One palette open at a time on the page: opening this one closes the others. */
const closeThis = (): void => palette.hide()
let releasePalette: (() => void) | null = null
watch(
  palette.open,
  (val) => {
    if (val && !releasePalette) releasePalette = claimPalette(closeThis)
    else if (!val && releasePalette) {
      releasePalette()
      releasePalette = null
    }
  },
  { immediate: true, flush: 'sync' },
)

watch(palette.open, (val) => {
  if (val !== props.modelValue) emit('update:modelValue', val)
})

function isHotkey(event: KeyboardEvent): boolean {
  if (!matchesHotkey(event, props.hotkey)) return false
  /* Open, the palette has focus: its own hotkey always closes it. */
  return palette.open.value || !props.hotkeyFilter || props.hotkeyFilter(event)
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
  const number = palette.scopePickerOpen.value ? 0 : pinnedNumberPressed(event)
  if (number) {
    event.preventDefault()
    void palette.activatePinned(number)
    return
  }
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

/* Tab and Backspace in the search box, handled before the focus trap sees
   Tab: Tab on an empty query opens the scope list (and walks it while it
   shows), Backspace on an empty box removes the last chip. */
function onInputKeydown(event: KeyboardEvent): void {
  if (isImeComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return
  if (event.key === 'Tab') {
    if (palette.scopePickerOpen.value) {
      event.preventDefault()
      if (event.shiftKey) palette.moveUp()
      else palette.moveDown()
    } else if (!event.shiftKey && palette.openScopePicker()) {
      event.preventDefault()
    }
  } else if (event.key === 'Backspace' && inputText.value === '') {
    if (palette.removeLastScope()) event.preventDefault()
  }
}

function removeChip(key: string): void {
  palette.removeScope(key)
  inputEl.value?.focus()
}

function pickScopeAt(index: number): void {
  palette.pickScope(index)
  inputEl.value?.focus()
}

onMounted(() => {
  window.addEventListener('keydown', onKeydown)
})
onBeforeUnmount(() => {
  releasePalette?.()
  releasePalette = null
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
        :class="scopeAttrs.class"
        :data-tnzi-ai-theme="scopeAttrs['data-tnzi-ai-theme']"
        :data-tnzi-ai-unthemed="scopeAttrs['data-tnzi-ai-unthemed']"
      >
        <div ref="dialogEl" class="t-cmdk">
          <div class="t-cmdk__input-row">
            <Icon icon="lucide:search" class="t-cmdk__icon" />
            <span
              v-for="chip in palette.activeScopes.value"
              :key="chip.key"
              class="t-cmdk__chip"
              data-cmdk-chip
              :data-cmdk-chip-kind="chip.kind"
            >
              <Icon v-if="chip.icon" :icon="chip.icon" class="t-cmdk__chip-icon" />
              <span class="t-cmdk__chip-label">{{ chip.label }}</span>
              <button
                type="button"
                class="t-cmdk__chip-remove"
                :aria-label="formatAiMessage(t.palette.removeScope, { scope: chip.label })"
                data-cmdk-chip-remove
                @click="removeChip(chip.key)"
              >
                <Icon icon="lucide:x" />
              </button>
            </span>
            <input
              ref="inputEl"
              v-model="inputText"
              type="text"
              role="combobox"
              aria-expanded="true"
              :aria-controls="palette.scopePickerOpen.value ? scopeListId : listId"
              :aria-activedescendant="activeDescendant"
              aria-autocomplete="list"
              class="t-cmdk__input"
              :placeholder="inputPlaceholder"
              autocomplete="off"
              spellcheck="false"
              @keydown="onInputKeydown"
            />
            <Icon v-if="palette.loading.value" icon="lucide:loader-circle" class="t-cmdk__spinner" :aria-label="t.palette.searching" data-cmdk-loading />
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

          <div
            v-if="palette.scopePickerOpen.value"
            :id="scopeListId"
            class="t-cmdk__results t-ai-scroll"
            role="listbox"
            :aria-label="t.palette.scopes"
            data-cmdk-scope-list
          >
            <div
              v-for="(choice, index) in palette.scopeResults.value"
              :id="scopeOptionId(index)"
              :key="choice.key"
              class="t-cmdk__item"
              :class="{ 't-cmdk__item--active': index === palette.scopeHighlightedIndex.value }"
              role="option"
              :aria-selected="index === palette.scopeHighlightedIndex.value"
              data-cmdk-scope
              :data-cmdk-scope-kind="choice.kind"
              @mousedown.prevent
              @click="pickScopeAt(index)"
              @mousemove="palette.scopeHighlightedIndex.value = index"
            >
              <Icon v-if="choice.icon" :icon="choice.icon" class="t-cmdk__item-icon" />
              <div class="t-cmdk__item-body">
                <div class="t-cmdk__item-label">{{ choice.label }}</div>
              </div>
            </div>
            <TStateView
              v-if="palette.scopeResults.value.length === 0"
              class="t-cmdk__empty"
              role="status"
              empty
              compact
              empty-icon="lucide:search-x"
              :empty-text="t.palette.noScopes"
            />
          </div>
          <div v-else :id="listId" ref="resultsEl" class="t-cmdk__results t-ai-scroll" role="listbox" :aria-label="t.sidebar.commandPalette">
            <div
              v-for="section in palette.sections.value"
              :key="section.key"
              class="t-cmdk__section"
              :class="{ 't-cmdk__section--create': section.kind === 'create' && palette.results.value.length > 1 }"
              role="group"
              :aria-label="section.category || undefined"
            >
              <div v-if="section.category" class="t-cmdk__section-title" aria-hidden="true" data-cmdk-section :data-cmdk-section-kind="section.kind">{{ section.category }}</div>
              <div
                v-for="{ action, index, number } in section.items"
                :id="optionId(index)"
                :key="action.id"
                class="t-cmdk__item"
                :class="{ 't-cmdk__item--active': isActive(index), 't-cmdk__item--create': section.kind === 'create', 't-cmdk__item--muted': action.muted }"
                role="option"
                :aria-selected="isActive(index)"
                :aria-keyshortcuts="number ? ariaNumberKeys(number) : undefined"
                :data-cmdk-index="index"
                :data-cmdk-number="number"
                :data-cmdk-create="section.kind === 'create' ? '' : undefined"
                :data-cmdk-muted="action.muted ? '' : undefined"
                @click="palette.moveTo(index); palette.activate()"
                @mousemove="palette.highlightedIndex.value !== index && palette.moveTo(index, { explicit: false })"
              >
                <Icon v-if="action.icon" :icon="action.icon" class="t-cmdk__item-icon" />
                <div class="t-cmdk__item-body">
                  <div class="t-cmdk__item-label"><template v-for="(part, i) in highlights.get(action.id)?.label ?? []" :key="i"><mark v-if="part.hit" class="t-cmdk__hit">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template></div>
                  <div v-if="action.description" class="t-cmdk__item-desc"><template v-for="(part, i) in highlights.get(action.id)?.description ?? []" :key="i"><mark v-if="part.hit" class="t-cmdk__hit">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template></div>
                </div>
                <TKbd v-if="number" :keys="numberKeys(number)" size="tiny" class="t-cmdk__item-kbd" data-cmdk-number-keys />
                <TKbd v-else-if="action.shortcut?.length" :keys="action.shortcut" size="tiny" class="t-cmdk__item-kbd" data-cmdk-kbd />
              </div>
            </div>
            <div v-for="name in palette.failedSources.value" :key="name" class="t-cmdk__note" role="status">
              {{ formatAiMessage(t.palette.sourceFailed, { source: name }) }}
            </div>
            <TStateView
              v-if="palette.results.value.length === 0"
              class="t-cmdk__empty"
              role="status"
              empty
              compact
              :empty-icon="palette.loading.value ? 'lucide:search' : 'lucide:search-x'"
              :empty-text="palette.loading.value ? t.palette.searching : t.palette.noResults"
            />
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
.t-cmdk__chip {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  flex-shrink: 0;
  max-width: 160px;
  padding: 2px 4px 2px 8px;
  border-radius: var(--tnzi-ai-radius-inner);
  background: var(--tnzi-ai-selected, rgba(0, 0, 0, 0.08));
  font-size: var(--tnzi-ai-font-size-sm);
  color: var(--tnzi-ai-text, inherit);
}
.t-cmdk__chip-icon {
  flex-shrink: 0;
  color: var(--tnzi-ai-text-secondary, rgba(0, 0, 0, 0.55));
}
.t-cmdk__chip-label {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-cmdk__chip-remove {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  padding: 2px;
  border: none;
  border-radius: var(--tnzi-ai-radius-inner);
  background: transparent;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  cursor: pointer;
}
.t-cmdk__chip-remove:hover {
  background: var(--tnzi-ai-hover, rgba(0, 0, 0, 0.04));
  color: var(--tnzi-ai-text, inherit);
}
.t-cmdk__input {
  flex: 1;
  min-width: 80px;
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
.t-cmdk__item-kbd {
  flex-shrink: 0;
}
/* The words found: the text's own colour, heavier, on no background. */
.t-cmdk__hit {
  background: none;
  color: inherit;
  font-weight: 600;
}
/* A muted row (a file the repository ignores): every text of it, and its icon, in the tertiary colour. */
.t-cmdk__item--muted .t-cmdk__item-label,
.t-cmdk__item--muted .t-cmdk__item-desc,
.t-cmdk__item--muted .t-cmdk__item-icon {
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
}
.t-cmdk__item--muted .t-cmdk__item-label {
  font-weight: 400;
}
.t-cmdk__item--create .t-cmdk__item-label {
  font-weight: 400;
}
.t-cmdk__section--create {
  border-top: 1px solid var(--tnzi-ai-divider, #ebebeb);
  padding-top: 4px;
}
/* A touch screen without a keyboard has no use for key caps. */
@media (hover: none) and (pointer: coarse) {
  .t-cmdk__item-kbd {
    display: none;
  }
}
.t-cmdk__section + .t-cmdk__section {
  margin-top: 4px;
}
.t-cmdk__section-title {
  padding: 8px 12px 4px;
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: 500;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
}
.t-cmdk__note {
  padding: 8px 12px;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
}
.t-cmdk__spinner {
  flex-shrink: 0;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  animation: t-cmdk-spin 1s linear infinite;
}
@keyframes t-cmdk-spin { to { transform: rotate(360deg); } }
@media (prefers-reduced-motion: reduce) {
  .t-cmdk__spinner { animation: none; }
}
.t-cmdk-fade-enter-active,
.t-cmdk-fade-leave-active { transition: opacity 120ms ease; }
.t-cmdk-fade-enter-from,
.t-cmdk-fade-leave-to { opacity: 0; }
</style>
