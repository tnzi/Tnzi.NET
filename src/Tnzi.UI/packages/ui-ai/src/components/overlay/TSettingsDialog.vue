<script setup lang="ts">
/**
 * @experimental
 * TSettingsDialog - a settings dialog: its sections down the left in groups set
 * apart by a gap, the open one beside them under its name; on a phone a
 * full-screen sheet with the sections in a row along the top.
 *
 * Built on `TDialog` (900 x min(740px, 90vh), flush body, full screen below
 * `narrowBreakpoint`), so it shares the dialog's chrome, focus trap, Escape,
 * stacking, page scroll lock, phone back gesture and `beforeClose` with every
 * other dialog of the package. The dialog's title is its accessible name and
 * its header. By default the pane has no heading of its own: the open section
 * is already marked in the list beside it; the pane is a region named after the
 * section (see `paneHeading` for the exception).
 * The pane is a dialog content page (`TContentPage variant="dialog"` inside it
 * takes its full width; what renders in it packs tighter).
 * The pane's gutter each side is `--tnzi-ai-settings-pane-padding-x` (24px)
 * in the centred dialog and `--tnzi-ai-settings-pane-padding-x-narrow` (14px)
 * in the narrow sheet: a section that lines up with that edge, or reaches past
 * it (`margin: 0 calc(-1 * var(...))`), reads them rather than the numbers.
 * Under the head the rail and the pane start one gap down (`--t-settings-top`,
 * 8px), so the first section and the pane's first row, or a content page's
 * toolbar controls, line up; a pane brings no top padding of its own.
 *
 * The consumer provides the section list and either a slot named after each
 * section id (each pane is mounted while its section is open and released when
 * the person moves on) or one default slot, given `{ activeSection, section }`,
 * which stays mounted across switches: for panes that keep unsaved input while
 * the person looks at another section (`v-show` per pane) or manage their own
 * mounting. With a default slot the named ones are not rendered. The component
 * keeps no settings of its own. A section may carry a badge:
 * how many things in it wait on the person, shown only when there are any
 * (`badge`, with `badgeLabel` for a screen reader). `#lead` goes above the
 * pane's content.
 *
 * Groups are set apart by a gap; `groupLabels` gives a group a heading (keyed
 * by the sections' `group`). A section's `tip` explains it: when a section has
 * one, each pane is headed with its section's name (`paneHeading`, on by
 * default once any section has a tip) and the tip is a `TInfoTip` beside that
 * heading, with the content it explains rather than on the list entry.
 *
 * Two optional blocks sit above the list, for a settings surface that has grown:
 * the account (`showAccount`, with a switcher button when `switchable`) and a
 * filter box (`searchable`). `#rail-header` replaces both; `#rail-footer` goes
 * under the list.
 *
 * Settings search: given a `searchIndex` (one `SettingsIndexEntry` per
 * setting), the box searches settings rather than section names, and while
 * something is typed the section list gives way to up to 50 settings found
 * (`searchSettings`). Choosing one opens its section, waits for its row
 * (`TSettingRow anchor`) to render, opens the folding groups around it,
 * scrolls it to the middle and marks it for about three seconds; if the person
 * acts meanwhile, it is left alone. Escape clears the search first, then
 * closes. `reveal(target)` (exposed) does the same from outside: a command
 * palette result, a link.
 */
import { provideContentPageVariant } from '../../headless/content-page'
import { computed, provide, ref, toRef, useId, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { TAvatar } from '@tnzi/ui/components'
import TDialog from './TDialog.vue'
import TInfoTip from '../controls/TInfoTip.vue'
import TStateView from '../controls/TStateView.vue'
import type { DialogCloseReason } from './dialog-motion'
import { useSettingsDialog, type SettingsSection } from '../../headless/useSettingsDialog'
import { useViewportBelow } from '../../headless/useViewportBelow'
import { useAiI18n } from '../../i18n/index'
import { searchSettings, type SettingsIndexEntry, type SettingsRevealTarget, type SettingsSearchResult } from '../../headless/settings-search'
import { SETTINGS_REVEAL_KEY, useSettingsReveal, type RevealOutcome } from '../../headless/settings-reveal'
import { highlightSegments } from '../../headless/text-match'

const props = withDefaults(
  defineProps<{
    modelValue: boolean
    sections: readonly SettingsSection[]
    activeSection?: string
    /** The dialog's title and accessible name. Defaults to the current locale's. */
    title?: string
    /** Asked before the dialog closes (Escape, backdrop, close button, back); `false` keeps it open. */
    beforeClose?: (reason: DialogCloseReason) => boolean | void | Promise<boolean | void>
    /** Headings of the section groups, keyed by the sections' `group`; a group without one is set apart by a gap only. */
    groupLabels?: Readonly<Record<string, string>>
    /** Show the filter box above the section list. Worth turning on past roughly half a dozen sections. */
    searchable?: boolean
    /** Show the account at the top of the section list. */
    showAccount?: boolean
    accountName?: string
    accountSubtitle?: string
    accountAvatar?: string | null
    /** Render the account-switcher button beside the account. */
    switchable?: boolean
    /**
     * Viewport width (px) below which the dialog is a full-screen sheet with the
     * sections along the top. Default 768, the same as `TChatApp`'s `sidebarMobileBreakpoint`.
     */
    narrowBreakpoint?: number
    /** Force the sheet (`true`) or the centred dialog (`false`); unset follows `narrowBreakpoint`. */
    narrow?: boolean
    /** On the sheet, back closes the dialog instead of leaving the page. Default true; false when the address keeps it open. */
    closeOnBack?: boolean
    /**
     * The pane's content fills the height under the section name with no
     * padding, and the pane does not scroll as a whole: for panels that scroll
     * their own body and keep an action bar on the dialog's bottom edge (its
     * divider full width). `#lead` stays at the top.
     * The same word as `TDialog`'s `flush`.
     */
    flush?: boolean
    /**
     * The open section's name as the pane's heading, with its `tip` beside it.
     * Unset: on when any section has a `tip`, so a dialog's panes are all
     * headed or none is.
     */
    paneHeading?: boolean
    /** One entry per setting: the search box then finds settings, and a result leads to its row. */
    searchIndex?: readonly SettingsIndexEntry[]
    /** Longest wait, in ms, for a revealed row to render (its section still loading). Default 5000. */
    revealTimeout?: number
  }>(),
  {
    searchIndex: undefined,
    revealTimeout: 5000,
    paneHeading: undefined,
    activeSection: undefined,
    title: undefined,
    beforeClose: undefined,
    closeOnBack: true,
    flush: false,
    narrowBreakpoint: 768,
    narrow: undefined,
    searchable: false,
    groupLabels: undefined,
    showAccount: false,
    accountName: '',
    accountSubtitle: '',
    accountAvatar: null,
    switchable: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [open: boolean]
  'update:activeSection': [id: string]
  'switch-account': []
}>()

const t = useAiI18n()
const titleText = computed(() => props.title ?? t.value.sidebar.settings)

const sectionsRef = toRef(() => props.sections as readonly SettingsSection[])
const dialog = useSettingsDialog({ sections: sectionsRef, initialSection: props.activeSection })

/* Opening moves to the section asked for; the filter starts empty each time. */
watch(
  () => props.modelValue,
  (open) => {
    if (open) dialog.show(props.activeSection)
    else {
      dialog.open.value = false
      dialog.query.value = ''
    }
  },
  { immediate: true },
)

watch(dialog.activeSection, (id) => {
  if (id !== props.activeSection) emit('update:activeSection', id)
})

watch(
  () => props.activeSection,
  (id) => {
    if (id && id !== dialog.activeSection.value) dialog.setSection(id)
  },
)

/* The pane is named after the open section (the list beside it shows which). */
const paneLabel = computed(() => dialog.currentSection.value?.label ?? titleText.value)
const showPaneHeading = computed(() => props.paneHeading ?? props.sections.some((section) => Boolean(section.tip)))
const paneHeadingId = `${useId()}-pane-heading`
provideContentPageVariant('dialog')
/* The filter shows headings only while nothing is typed: a filtered list is a short run of matches. */
function groupHeading(key: string | number): string {
  if (dialog.query.value.trim() || isNarrow.value) return ''
  return props.groupLabels?.[String(key)] ?? ''
}
const uid = `t-settings-${useId()}`
const hasResults = computed(() => dialog.groupedSections.value.length > 0)
const accountDisplayName = computed(() => props.accountName || t.value.account.fallbackName)

const viewportNarrow = useViewportBelow(() => props.narrowBreakpoint)
const isNarrow = computed(() => props.narrow ?? viewportNarrow.value)

const dialogRef = ref<{ panel: HTMLElement | null } | null>(null)
const paneEl = ref<HTMLElement | null>(null)

/* -- Settings search -- */
const showSearch = computed(() => props.searchable || Boolean(props.searchIndex))
const searching = computed(() => Boolean(props.searchIndex) && dialog.query.value.trim() !== '')
const searchResults = computed<readonly SettingsSearchResult[]>(() =>
  searching.value ? searchSettings(props.searchIndex ?? [], dialog.query.value, { sections: props.sections }) : [],
)
const resultKey = (entry: SettingsIndexEntry): string => `${entry.section}/${entry.anchor}`
const chosenResult = ref<string | null>(null)
watch(dialog.query, () => {
  chosenResult.value = null
})
function resultPath(entry: SettingsIndexEntry): string {
  const section = props.sections.find((s) => s.id === entry.section)?.label
  return [section, ...(entry.path ?? [])].filter(Boolean).join(' › ')
}

const revealer = useSettingsReveal()
provide(SETTINGS_REVEAL_KEY, { openGroups: revealer.openGroups })

/**
 * Opens the target's section and brings its row into view (see the component
 * comment). Resolves to how it went; an unknown section changes nothing.
 */
async function reveal(target: SettingsRevealTarget): Promise<RevealOutcome | 'unknown-section'> {
  if (!props.sections.some((s) => s.id === target.section)) return 'unknown-section'
  dialog.setSection(target.section)
  if (!target.anchor) {
    revealer.cancel()
    return 'revealed'
  }
  const outcome = await revealer.start(() => paneEl.value, target.anchor, target.groups ?? [], { timeout: props.revealTimeout })
  revealer.openGroups.value = []
  return outcome
}

function chooseResult(result: SettingsSearchResult): void {
  chosenResult.value = resultKey(result.entry)
  /* On the sheet the results cover the pane: clear the search to show it. */
  if (isNarrow.value) dialog.query.value = ''
  void reveal(result.entry)
}

/* Escape clears a search before it closes the dialog. */
function guardedBeforeClose(reason: DialogCloseReason): boolean | void | Promise<boolean | void> {
  if (reason === 'escape' && dialog.query.value !== '') {
    dialog.query.value = ''
    return false
  }
  return props.beforeClose?.(reason)
}
const beforeCloseHook = computed(() => (showSearch.value ? guardedBeforeClose : props.beforeClose))

watch(
  () => props.modelValue,
  (open) => {
    if (!open) revealer.cancel()
  },
)

defineExpose({ reveal })

/* Focus opens on the panel itself, as `TDialog` does when it has no field:
   not on the filter box or a field of the open section (a phone would raise
   its keyboard over a dialog the person has not looked at yet), and not on an
   entry of the list, whose focus line would light up on open. Tab goes on
   from the panel into the list. */
function initialFocus(): HTMLElement | null {
  return dialogRef.value?.panel ?? null
}

function setOpen(open: boolean): void {
  emit('update:modelValue', open)
}
</script>

<template>
  <TDialog
    ref="dialogRef"
    :model-value="modelValue"
    :title="titleText"
    :width="900"
    height="min(740px, 90vh)"
    flush
    narrow-layout="fullscreen"
    :narrow="isNarrow"
    :close-on-back="closeOnBack"
    :before-close="beforeCloseHook"
    :initial-focus="initialFocus"
    class="t-settings-dialog"
    @update:model-value="setOpen"
  >
    <div class="t-settings" :class="{ 't-settings--sheet': isNarrow, 't-settings--flush': flush, 't-settings--searching': searching }">
      <div class="t-settings__rail">
        <slot name="rail-header">
          <div v-if="showAccount" class="t-settings__account">
            <TAvatar :src="accountAvatar ?? undefined" :name="accountDisplayName" :size="28" :max-initials="2" />
            <div class="t-settings__account-text">
              <span class="t-settings__account-name">{{ accountDisplayName }}</span>
              <span v-if="accountSubtitle" class="t-settings__account-sub">{{ accountSubtitle }}</span>
            </div>
            <button
              v-if="switchable"
              type="button"
              class="t-settings__account-switch"
              :aria-label="t.account.switchAccount"
              @click="emit('switch-account')"
            >
              <Icon icon="lucide:chevrons-up-down" aria-hidden="true" />
            </button>
          </div>

          <div v-if="showSearch" class="t-settings__search">
            <Icon icon="lucide:search" class="t-settings__search-icon" aria-hidden="true" />
            <input
              v-model="dialog.query.value"
              type="search"
              class="t-settings__search-input"
              :placeholder="t.settings.search"
              :aria-label="t.settings.searchAria"
            />
          </div>
        </slot>

        <nav v-if="searching" class="t-settings__nav t-settings__results t-ai-scroll" :aria-label="t.settings.results" data-settings-results>
          <button
            v-for="result in searchResults"
            :key="resultKey(result.entry)"
            type="button"
            class="t-settings__item t-settings__result"
            :class="{ 'is-active': chosenResult === resultKey(result.entry) }"
            :aria-current="chosenResult === resultKey(result.entry) ? 'true' : undefined"
            :data-settings-result="resultKey(result.entry)"
            @click="chooseResult(result)"
          >
            <Icon v-if="result.entry.icon" :icon="result.entry.icon" class="t-settings__item-icon" aria-hidden="true" />
            <span class="t-settings__result-text">
              <span class="t-settings__result-title"><template v-for="(part, i) in highlightSegments(result.entry.title, result.titleRanges)" :key="i"><mark v-if="part.hit" class="t-settings__hit">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template></span>
              <span v-if="resultPath(result.entry)" class="t-settings__result-path">{{ resultPath(result.entry) }}</span>
            </span>
          </button>
          <TStateView v-if="!searchResults.length" class="t-settings__nav-empty" empty compact empty-icon="lucide:search-x" :empty-text="t.settings.noResults" />
        </nav>
        <nav v-else class="t-settings__nav t-ai-scroll" :aria-label="t.settings.sections">
          <div
            v-for="group in dialog.groupedSections.value"
            :key="group.key"
            class="t-settings__group"
            :role="groupHeading(group.key) ? 'group' : undefined"
            :aria-labelledby="groupHeading(group.key) ? `${uid}-group-${group.key}` : undefined"
          >
            <div v-if="groupHeading(group.key)" :id="`${uid}-group-${group.key}`" class="t-settings__group-title" data-section-group-title>
              {{ groupHeading(group.key) }}
            </div>
            <div
              v-for="section in group.sections"
              :key="section.id"
              class="t-settings__entry"
            >
              <button
                type="button"
                class="t-settings__item"
                :class="{ 'is-active': section.id === dialog.activeSection.value }"
                :aria-current="section.id === dialog.activeSection.value ? 'page' : undefined"
                :data-section-id="section.id"
                @click="dialog.setSection(section.id)"
              >
                <Icon v-if="section.icon" :icon="section.icon" class="t-settings__item-icon" aria-hidden="true" />
                <span class="t-settings__item-label">{{ section.label }}</span>
                <span v-if="section.badge" class="t-settings__badge" data-section-badge>
                  <span aria-hidden="true">{{ section.badge }}</span>
                  <span v-if="section.badgeLabel" class="sr-only">{{ section.badgeLabel }}</span>
                </span>
              </button>
            </div>
          </div>
          <TStateView v-if="!hasResults" class="t-settings__nav-empty" empty compact empty-icon="lucide:search-x" :empty-text="t.settings.noResults" />
        </nav>

        <slot name="rail-footer" />
      </div>

      <section
        ref="paneEl"
        class="t-settings__content t-ai-scroll"
        :aria-label="showPaneHeading && dialog.currentSection.value ? undefined : paneLabel"
        :aria-labelledby="showPaneHeading && dialog.currentSection.value ? paneHeadingId : undefined"
        data-settings-pane
      >
        <slot name="lead" />
        <div class="t-settings__body">
          <div v-if="showPaneHeading && dialog.currentSection.value" class="t-settings__pane-head" data-settings-pane-head>
            <h2 :id="paneHeadingId" class="t-settings__pane-title">{{ dialog.currentSection.value.label }}</h2>
            <span v-if="dialog.currentSection.value.tip" class="t-settings__pane-tip" data-section-tip>
              <TInfoTip :text="dialog.currentSection.value.tip" :label="dialog.currentSection.value.label" align="start" width="sm" />
            </span>
          </div>
          <!-- One default slot stays mounted across sections; a named slot per
               section is its own fragment (keyed by its name), rebuilt on each switch. -->
          <slot v-if="$slots.default" :active-section="dialog.activeSection.value" :section="dialog.currentSection.value" />
          <slot v-else :name="dialog.activeSection.value" :section="dialog.currentSection.value" />
        </div>
      </section>
    </div>
  </TDialog>
</template>

<style scoped>
.t-settings {
  /* The one gap between the dialog's head and what is under it, the same in
     the rail and the pane: the head already leaves room under its title, so
     the columns add only this. A dialog content page's toolbar row takes it as
     its own top padding (its head reaches up into it and sticks there). */
  --t-settings-top: var(--tnzi-ai-space-sm);
  display: flex;
  height: 100%;
  min-height: 0;
}
.t-settings__rail {
  display: flex;
  flex-direction: column;
  flex: none;
  width: 186px;
  min-height: 0;
  border-right: 1px solid var(--tnzi-ai-border);
}
.t-settings__nav {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 14px;
  flex: 1;
  min-height: 0;
  padding: var(--t-settings-top) 10px 12px;
  overflow-y: auto;
}
.t-settings__group {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.t-settings__group-title {
  padding: 4px 10px 2px;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: 500;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
/* An entry: the section's button. */
.t-settings__entry {
  display: flex;
}
.t-settings__entry > .t-settings__item {
  flex: 1;
  min-width: 0;
}
.t-settings__item {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 32px;
  padding: 5px 10px;
  box-sizing: border-box;
  border: 0;
  border-radius: var(--tnzi-ai-radius-control);
  background: none;
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  text-align: left;
  cursor: pointer;
}
.t-settings__item:hover {
  background: var(--tnzi-ai-hover);
}
.t-settings__item.is-active {
  background: var(--tnzi-ai-selected);
  font-weight: 500;
}
.t-settings__item:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: -2px;
}
.t-settings__item-icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary);
}
.t-settings__item-label {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-settings__badge {
  /* Holds its screen reader words, which would otherwise widen the scrolling box around. */
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex: none;
  min-width: 18px;
  height: 18px;
  margin-left: auto;
  padding: 0 5px;
  box-sizing: border-box;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-warning);
  color: var(--tnzi-ai-on-status);
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 600;
  line-height: 1;
  font-variant-numeric: tabular-nums;
}
/* The framework's compact empty state; the rail is narrow, so less air at the sides. */
.t-settings__nav-empty {
  padding-inline: 8px;
}

/* -- The account, above the list -- */
.t-settings__account {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: var(--t-settings-top) 10px 4px 12px;
}
.t-settings__account-text {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
}
.t-settings__account-name,
.t-settings__account-sub {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-settings__account-name {
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
.t-settings__account-sub {
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-secondary);
}
.t-settings__account-switch {
  display: grid;
  place-items: center;
  flex: none;
  width: 24px;
  height: 24px;
  padding: 0;
  border: 0;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: none;
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-md);
  cursor: pointer;
}
.t-settings__account-switch:hover {
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text);
}
.t-settings__account-switch:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
}

/* -- The filter, above the list: a 30px field like `.t-input` -- */
.t-settings__search {
  position: relative;
  display: flex;
  align-items: center;
  margin: var(--t-settings-top) 10px 0;
}
.t-settings__account + .t-settings__search {
  margin-top: 8px;
}
.t-settings__search-icon {
  position: absolute;
  left: 9px;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
  color: var(--tnzi-ai-text-tertiary);
  pointer-events: none;
}
.t-settings__search-input {
  width: 100%;
  height: 30px;
  box-sizing: border-box;
  padding: 0 8px 0 28px;
  border: 1px solid var(--tnzi-ai-border);
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  outline: none;
}
.t-settings__search-input::placeholder {
  color: var(--tnzi-ai-text-tertiary);
}
.t-settings__search-input:focus {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}

/* -- The pane: the open section's name over its content; the pane scrolls -- */
.t-settings__content {
  position: relative;
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
  min-height: 0;
  overflow-y: auto;
  overflow-wrap: break-word;
}
.t-settings__pane-head {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-height: var(--tnzi-ai-control-height, var(--tnzi-ai-height-sm));
  margin-bottom: var(--tnzi-ai-space-xs, 4px);
}
.t-settings__pane-tip {
  display: inline-flex;
  flex: none;
}
.t-settings__pane-title {
  margin: 0;
  min-width: 0;
  overflow: hidden;
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-font-size-lg);
  font-weight: 600;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-settings__body {
  /* A dialog content page's sticky head reaches across these gutters, so its
     background and hairline span the pane. */
  --t-content-page-dialog-bleed: var(--tnzi-ai-settings-pane-padding-x, 24px);
  --t-content-page-dialog-bg: var(--tnzi-ai-surface);
  --t-content-page-dialog-top: var(--t-settings-top);
  padding: var(--t-settings-top) var(--tnzi-ai-settings-pane-padding-x, 24px) 24px;
}

/* -- A phone: a full-screen sheet, the sections in a row along the top -- */
.t-settings--sheet {
  flex-direction: column;
}
.t-settings--sheet .t-settings__rail {
  width: auto;
  border-right: 0;
  border-bottom: 1px solid var(--tnzi-ai-border);
}
.t-settings--sheet .t-settings__nav {
  position: relative;
  flex-direction: row;
  gap: 2px;
  padding: var(--t-settings-top) 8px 8px;
  overflow: auto hidden;
  scrollbar-width: none;
}
.t-settings--sheet .t-settings__group {
  flex: none;
  flex-direction: row;
}
.t-settings--sheet .t-settings__item {
  flex: none;
  white-space: nowrap;
}
.t-settings--sheet .t-settings__entry {
  flex: none;
}
.t-settings--sheet .t-settings__account {
  padding: var(--t-settings-top) var(--tnzi-ai-settings-pane-padding-x-narrow, 14px) 0;
}
.t-settings--sheet .t-settings__search {
  margin: var(--t-settings-top) var(--tnzi-ai-settings-pane-padding-x-narrow, 14px) 0;
}
.t-settings--sheet .t-settings__body {
  --t-content-page-dialog-bleed: var(--tnzi-ai-settings-pane-padding-x-narrow, 14px);
  padding: var(--t-settings-top) var(--tnzi-ai-settings-pane-padding-x-narrow, 14px) 24px;
}
/* 16px on a phone, so iOS does not zoom the page when the filter is focused. */
/* -- Flush: the content owns its height, scrolling and spacing. Last, so it
   also wins over the sheet's padding. -- */
.t-settings--flush .t-settings__content {
  overflow: hidden;
}
.t-settings--flush .t-settings__body {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-height: 0;
  padding: 0;
}
/* Flush, the pane's heading keeps the gutters the body no longer has. */
.t-settings--flush .t-settings__pane-head {
  flex: none;
  padding: var(--t-settings-top) var(--tnzi-ai-settings-pane-padding-x, 24px) 0;
}
.t-settings--sheet.t-settings--flush .t-settings__pane-head {
  padding-inline: var(--tnzi-ai-settings-pane-padding-x-narrow, 14px);
}
/* -- Settings search: results in place of the sections -- */
.t-settings__result {
  align-items: flex-start;
}
.t-settings__result .t-settings__item-icon {
  margin-top: 3px;
}
.t-settings__result-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.t-settings__result-title,
.t-settings__result-path {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-settings__result-path {
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-xs);
}
.t-settings__hit {
  background: none;
  color: inherit;
  font-weight: 600;
}
/* On the sheet the results take the screen, one under another. */
.t-settings--sheet.t-settings--searching .t-settings__rail {
  flex: 1;
  min-height: 0;
  border-bottom: 0;
}
.t-settings--sheet .t-settings__results {
  position: relative;
  flex-direction: column;
  overflow: hidden auto;
}
.t-settings--sheet.t-settings--searching .t-settings__content {
  display: none;
}
/* The revealed setting, marked for a few seconds; its own focus needs no ring. */
.t-settings__content :deep([data-setting-anchor]) {
  border-radius: var(--tnzi-ai-radius-control);
  transition: background-color 600ms ease, box-shadow 600ms ease;
}
.t-settings__content :deep([data-setting-anchor]:focus) {
  outline: none;
}
.t-settings__content :deep([data-setting-revealed]) {
  background: var(--tnzi-ai-accent-soft);
  box-shadow: 0 0 0 6px var(--tnzi-ai-accent-soft);
  transition: none;
}
@media (prefers-reduced-motion: reduce) {
  .t-settings__content :deep([data-setting-anchor]) {
    transition: none;
  }
}
@media (max-width: 640px) {
  .t-settings__search-input {
    font-size: var(--tnzi-ai-font-size-lg);
  }
}
</style>
