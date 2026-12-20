<script setup lang="ts">
/**
 * @experimental
 * TThreadList - the recent conversations section of a chat sidebar.
 *
 * A `TSidebarSection`: a heading that folds the list away (the label is the
 * toggle; a chevron shows on hover; remembered under `collapseStorageKey`),
 * with actions that appear on hover or keyboard focus: View all, Search, and a
 * menu to filter, group and sort. Then a row per conversation: the title
 * alone, and a "..." menu with rename, archive and delete. A list of the
 * application's own in the same sidebar uses `TSidebarSection` too, so the two
 * headings cannot drift apart.
 *
 * Filtering and ordering are the consumer's (`preferences` + `update:preferences`,
 * which `useChatThreads().recents` sends to the server so paging stays right);
 * grouping only arranges the rows given. Without `preferences` there is no
 * filter menu and no grouping, which is how the list looked before.
 *
 * Delete confirms **inline** rather than through a modal: a conversation list
 * is a place people delete things quickly, and a dialog per row would be
 * heavier than the action it guards. The confirmation is a single-value state
 * machine owned here (`confirmingId`), so at most one row is mid-confirm. The
 * same goes for renaming (`renamingId`).
 *
 * Row geometry deliberately matches `TSidebarNav`'s items (height, padding,
 * gap, radius, column inset), so the rows line up with the nav above. Every
 * title starts at the same x, where the nav's icons do. A row's origin icon
 * (`threadIcon`) sits at its end, in the place of the "..." menu: at rest the
 * rows with an origin show it and the others show nothing there; on hover,
 * keyboard focus, an open menu or a touch screen the "..." takes its place. The
 * origin's label is the start of the row button's accessible name.
 * Hovering a row (or focusing it from the keyboard) shows when the conversation
 * was last active, relative within a week and a date past it, with the origin's
 * label on a second line (`threadActivityTooltip`, which a consumer's own list
 * uses to read the same).
 * A conversation waiting for the user (`awaitingOwner`), with a turn going on
 * (`running`) or with a reply not seen yet (`unread`) shows that in the same cell
 * instead of its origin (`TThreadStatus`), and the row's name ends with the state
 * in words.
 *
 * The rows are drawn in the order given; `useChatThreads` keeps them in the list's
 * order (`compareThreads`: awaiting the user, then running, then the rest, each by
 * the user's last message). Grouped by date, the first two tiers sit above the date
 * headings under headings of their own (Needs you, Working), and the rest are
 * grouped on the user's last message (on creation when sorted by it).
 */
import { computed, nextTick, ref } from 'vue'
import { Icon } from '@iconify/vue'
import { isImeComposing } from '@tnzi/core/utils'
import { useAiI18n } from '../../i18n/index'
import { vTitleReveal } from '../../headless/title-reveal'
import { vTooltip } from '../../headless/tooltip'
import { useThreadActivityTooltip } from './thread-activity-tooltip'
import TActionMenu, { type ActionMenuItem } from '../overlay/TActionMenu.vue'
import TSidebarSection from '../layout/TSidebarSection.vue'
import TThreadIcon from './TThreadIcon.vue'
import TThreadStatus from './TThreadStatus.vue'
import { resolveThreadIcon, type ThreadIcon, type ThreadIconResolver } from './thread-icon'
import {
  RECENTS_ACTIVITY_WINDOWS,
  RECENTS_GROUP_BYS,
  RECENTS_SORTS,
  RECENTS_STATUSES,
  formatRecentsMonth,
  groupThreadsByDate,
  isRecentsFiltered,
  type RecentsPreferences,
} from '../../headless/recents'

export interface ThreadItem {
  readonly id: string
  readonly title: string
  /** Last activity (ISO): any message, the user's or a reply. Shown in the row's tooltip, not ordered by. */
  readonly updatedAt?: string
  /**
   * When the user last sent a message in the conversation (ISO; `AgentThreadDto.lastUserMessageTime`).
   * Each tier of the list is ordered and grouped by it, or by `createdAt` when it is missing
   * (`compareThreads` in `headless/recents`).
   */
  readonly userMessageAt?: string
  /** Creation time (ISO); grouping by date uses it when the list is sorted by creation. */
  readonly createdAt?: string
  /** Archived conversations leave the Active list (see `RecentThreadsController`). */
  readonly archived?: boolean
  /**
   * The server is still generating an AI title: `title` is the fallback and will change
   * (`useChatThreads` reads the thread again until it does).
   */
  readonly titlePending?: boolean
  /**
   * Where the conversation came from (`AgentThreadDto.origin`): a value the
   * application defines. The lists do not read it themselves; a `threadIcon`
   * resolver usually does.
   */
  readonly origin?: string
  /**
   * A turn of the conversation is going on (`AgentThreadDto.running`, or the turn streaming on
   * screen): the row's end shows a quiet running mark in place of the origin icon.
   */
  readonly running?: boolean
  /**
   * A turn of the conversation is blocked waiting for the user (`AgentThreadDto.awaitingOwner`: a
   * permission request, a question, an application's confirmation card): the row goes to the top of
   * the list and its end shows an accent mark (it takes precedence over the running and unread marks).
   */
  readonly awaitingOwner?: boolean
  /**
   * A reply landed that the user has not seen (`AgentThreadDto.unread`): the row's end shows an
   * accent dot in place of the origin icon (a running mark takes precedence).
   */
  readonly unread?: boolean
  /**
   * The conversation was forked from another one (`AgentThreadDto.forkedFrom`): the source
   * thread's id. The row marks it before its title, which is the source's.
   */
  readonly forkedFrom?: string
  /**
   * An optimistic row for a conversation the backend has not committed yet
   * (`useChatThreads` adds one on the first turn). It IS the conversation on
   * screen, so it renders as the active row, and it has nothing server-side
   * to act on, so it has no actions menu.
   */
  readonly pending?: boolean
}

const props = withDefaults(
  defineProps<{
    threads?: ReadonlyArray<ThreadItem>
    activeThreadId?: string
    /**
     * A thread being opened (`useChatThreads().openingThreadId`): it takes the
     * highlight from `activeThreadId` at once, with a spinner at its end,
     * while its transcript loads.
     */
    openingThreadId?: string
    /** Section heading. Defaults to the current locale's; pass '' for none. */
    label?: string
    /** Delete in each row's menu, confirmed inline. */
    enableDelete?: boolean
    /** Inline confirm prompt. Defaults to the current locale's. */
    confirmLabel?: string
    /** Rename in each row's menu (`rename`). */
    enableRename?: boolean
    /** Archive / Unarchive in each row's menu (`archive` / `unarchive`). */
    enableArchive?: boolean
    /** A `+` (new chat) among the header actions. */
    showAddButton?: boolean
    /** A View all header action (`view-all`). */
    showViewAll?: boolean
    /**
     * A Search header action that opens a search box. Typing emits `search`
     * (debounced); the consumer filters (`useChatThreads().searchThreads`).
     */
    searchable?: boolean
    /**
     * The list's filter, order and grouping. Given, the header has a "Filter and
     * group" menu (`update:preferences` with the changed fields) and rows are
     * grouped as it says.
     */
    preferences?: RecentsPreferences
    /** Clicking the label folds the list away. */
    collapsible?: boolean
    /**
     * Maps a thread to the icon shown before its title (`{ icon, label }`), or
     * null for none. The label is the icon's tooltip and accessible name.
     */
    threadIcon?: ThreadIconResolver
    /** Whether the list is folded away. Optional `v-model:collapsed`. */
    collapsed?: boolean
    /** localStorage key the fold is remembered under (`TSidebarSection`'s `storageKey`). */
    collapseStorageKey?: string | null
    /** More threads exist than the list shows: a "Show more" row emits `load-more`. */
    hasMore?: boolean
    /** A page is loading (the "Show more" row is disabled). */
    loadingMore?: boolean
  }>(),
  {
    threads: () => [],
    activeThreadId: undefined,
    openingThreadId: undefined,
    label: undefined,
    enableDelete: true,
    confirmLabel: undefined,
    enableRename: false,
    enableArchive: false,
    showAddButton: false,
    showViewAll: false,
    searchable: false,
    preferences: undefined,
    threadIcon: undefined,
    collapsible: true,
    collapsed: undefined,
    collapseStorageKey: null,
    hasMore: false,
    loadingMore: false,
  },
)

const emit = defineEmits<{
  select: [threadId: string]
  delete: [threadId: string]
  rename: [threadId: string, title: string]
  archive: [threadId: string]
  unarchive: [threadId: string]
  add: []
  'view-all': []
  /** The search text changed ('' = cleared). Debounced. */
  search: [keyword: string]
  /** The user asked for the next page of threads. */
  'load-more': []
  /** Fields of `preferences` the user changed. */
  'update:preferences': [patch: Partial<RecentsPreferences>]
  'update:collapsed': [collapsed: boolean]
}>()

const t = useAiI18n()
const labelText = computed(() => props.label ?? t.value.chat.threadsLabel)
const confirmText = computed(() => props.confirmLabel ?? t.value.chat.deleteConfirm)

// ---------------------------------------------------------------- search

/* The last text searched for, as `TSidebarSection` reports it: a list narrowed
   by it that comes back empty says "nothing matches". */
const keyword = ref('')

function onSearch(value: string): void {
  keyword.value = value
  emit('search', value)
}

// ---------------------------------------------------------------- filter menu

const statusLabels = computed(() => ({
  active: t.value.recents.statusActive,
  archived: t.value.recents.statusArchived,
  all: t.value.recents.statusAll,
}))
const windowLabels = computed(() => ({
  '1d': t.value.recents.window1d,
  '3d': t.value.recents.window3d,
  '7d': t.value.recents.window7d,
  '30d': t.value.recents.window30d,
  all: t.value.recents.windowAll,
}))
const groupLabels = computed(() => ({ date: t.value.recents.groupDate, none: t.value.recents.groupNone }))
const sortLabels = computed(() => ({
  name: t.value.recents.sortName,
  created: t.value.recents.sortCreated,
  lastMessage: t.value.recents.sortLastMessage,
}))

const filterItems = computed<ActionMenuItem[]>(() => {
  const p = props.preferences
  if (!p) return []
  return [
    {
      id: 'status',
      label: t.value.recents.status,
      value: statusLabels.value[p.status],
      children: RECENTS_STATUSES.map((s) => ({ id: `status:${s}`, label: statusLabels.value[s], checked: p.status === s })),
    },
    {
      id: 'lastActivity',
      label: t.value.recents.lastActivity,
      value: windowLabels.value[p.lastActivity],
      children: RECENTS_ACTIVITY_WINDOWS.map((w) => ({
        id: `lastActivity:${w}`,
        label: windowLabels.value[w],
        checked: p.lastActivity === w,
      })),
    },
    {
      id: 'groupBy',
      label: t.value.recents.groupBy,
      value: groupLabels.value[p.groupBy],
      dividerBefore: true,
      children: RECENTS_GROUP_BYS.map((g) => ({ id: `groupBy:${g}`, label: groupLabels.value[g], checked: p.groupBy === g })),
    },
    {
      id: 'sort',
      label: t.value.recents.sortBy,
      value: sortLabels.value[p.sort],
      children: RECENTS_SORTS.map((s) => ({ id: `sort:${s}`, label: sortLabels.value[s], checked: p.sort === s })),
    },
  ]
})

function onFilterSelect(id: string): void {
  const [field, value] = id.split(':')
  if (!field || !value) return
  emit('update:preferences', { [field]: value } as Partial<RecentsPreferences>)
}

// ---------------------------------------------------------------- rows

/* The row that reads as "the conversation you are in". A click moves it at
   once, before the transcript arrives; otherwise the previous row stayed lit
   for the whole load and the click looked ignored. The optimistic row of a
   new conversation is the one on screen until something else is opened. */
function isHighlighted(thread: ThreadItem): boolean {
  if (props.openingThreadId) return thread.id === props.openingThreadId
  return thread.id === props.activeThreadId || Boolean(thread.pending)
}

interface ThreadSection {
  readonly key: string
  readonly heading: string
  readonly threads: readonly ThreadItem[]
}

const sections = computed<ThreadSection[]>(() => {
  const p = props.preferences
  if (!p || p.groupBy !== 'date') return [{ key: 'all', heading: '', threads: props.threads }]
  const now = new Date()
  const headings: Record<string, string> = {
    awaitingOwner: t.value.recents.groupAwaitingOwner,
    running: t.value.recents.groupRunning,
    today: t.value.recents.today,
    yesterday: t.value.recents.yesterday,
    previous7: t.value.recents.previous7,
    previous30: t.value.recents.previous30,
  }
  return groupThreadsByDate(props.threads, { now, field: p.sort === 'created' ? 'createdAt' : 'lastMessage' }).map((group) => ({
    key: group.key,
    heading: group.month ? formatRecentsMonth(group.month, now, t.value.recents.dateLocale) : headings[group.key] ?? '',
    threads: group.threads,
  }))
})

/* Something narrows the list, so an empty one means "nothing matches" rather
   than "no conversations yet" (a new account, where the section stays quiet). */
const isNarrowed = computed(() => {
  const p = props.preferences
  return Boolean(keyword.value) || (p !== undefined && (p.status !== 'active' || p.lastActivity !== 'all'))
})

/* Each row's icon, resolved once per change of the list or the resolver. */
const icons = computed(() =>
  new Map(props.threads.map((thread) => [thread.id, resolveThreadIcon(props.threadIcon, thread, t.value.chat.forkedConversation)])),
)
const iconOf = (thread: ThreadItem): ThreadIcon | null => icons.value.get(thread.id) ?? null

/* The row's tooltip: when it was last active, then its origin. Not on a touch
   screen: a long press on a row is not asked to label it, and a tooltip's long
   press would swallow the tap that follows. */
const activityTooltip = useThreadActivityTooltip()
const rowTooltip = (thread: ThreadItem) => ({
  text: activityTooltip.value(thread, iconOf(thread)?.label),
  side: 'right' as const,
  touch: 'none' as const,
  disabled: menuOpenId.value === thread.id,
})

function rowItems(thread: ThreadItem): ActionMenuItem[] {
  const items: ActionMenuItem[] = []
  if (props.enableRename) items.push({ id: 'rename', label: t.value.recents.rename, icon: 'lucide:pencil' })
  if (props.enableArchive) {
    items.push(
      thread.archived
        ? { id: 'unarchive', label: t.value.recents.unarchive, icon: 'lucide:archive-restore' }
        : { id: 'archive', label: t.value.recents.archive, icon: 'lucide:archive' },
    )
  }
  if (props.enableDelete) {
    items.push({ id: 'delete', label: t.value.recents.delete, icon: 'lucide:trash-2', danger: true, dividerBefore: items.length > 0 })
  }
  return items
}

const hasRowActions = computed(() => props.enableDelete || props.enableRename || props.enableArchive)

/* Only one row is ever mid-confirm or mid-rename; starting either on a row
   cancels it on any other. */
const confirmingId = ref<string | null>(null)
const renamingId = ref<string | null>(null)
const renameText = ref('')
let renameInput: HTMLInputElement | null = null
/** The row whose "..." menu is open, so its button stays shown. */
const menuOpenId = ref<string | null>(null)

function onRowMenuOpen(id: string, open: boolean): void {
  if (open) menuOpenId.value = id
  else if (menuOpenId.value === id) menuOpenId.value = null
}

function bindRenameInput(el: unknown): void {
  renameInput = el instanceof HTMLInputElement ? el : null
}

function onRowAction(thread: ThreadItem, action: string): void {
  switch (action) {
    case 'rename':
      void startRename(thread)
      break
    case 'archive':
      emit('archive', thread.id)
      break
    case 'unarchive':
      emit('unarchive', thread.id)
      break
    case 'delete':
      renamingId.value = null
      confirmingId.value = thread.id
      break
  }
}

async function startRename(thread: ThreadItem): Promise<void> {
  confirmingId.value = null
  renamingId.value = thread.id
  renameText.value = thread.title
  await nextTick()
  renameInput?.focus()
  renameInput?.select()
}

function commitRename(thread: ThreadItem): void {
  if (renamingId.value !== thread.id) return
  const title = renameText.value.trim()
  renamingId.value = null
  if (title && title !== thread.title) emit('rename', thread.id, title)
}

function onRenameKeydown(event: KeyboardEvent, thread: ThreadItem): void {
  if (isImeComposing(event)) return
  if (event.key === 'Enter') {
    event.preventDefault()
    commitRename(thread)
  } else if (event.key === 'Escape') {
    event.preventDefault()
    renamingId.value = null
  }
}

function confirmDelete(id: string): void {
  emit('delete', id)
  confirmingId.value = null
}

function cancelDelete(): void {
  confirmingId.value = null
}
</script>

<template>
  <TSidebarSection
    class="t-thread-list"
    :label="labelText"
    :collapsible="collapsible"
    :collapsed="collapsed"
    :storage-key="collapseStorageKey"
    :show-view-all="showViewAll"
    :searchable="searchable"
    :filter-items="preferences ? filterItems : undefined"
    :filter-active="isRecentsFiltered(preferences)"
    :show-add-button="showAddButton"
    @update:collapsed="(value) => emit('update:collapsed', value)"
    @view-all="emit('view-all')"
    @search="onSearch"
    @filter-select="onFilterSelect"
    @add="emit('add')"
  >
    <div v-if="isNarrowed && threads.length === 0" class="t-thread-list__empty">
      {{ t.chat.noThreadsFound }}
    </div>

    <template v-for="section in sections" :key="section.key">
      <div v-if="section.heading" class="t-thread-list__group">{{ section.heading }}</div>
      <div
        v-for="thread in section.threads"
        :key="thread.id"
        class="t-thread-list__row"
        data-title-reveal-host
        :class="{
          'is-active': isHighlighted(thread),
          'is-opening': thread.id === openingThreadId,
          'is-menu-open': menuOpenId === thread.id,
        }"
      >
        <template v-if="confirmingId === thread.id">
          <span class="t-thread-list__confirm-label">{{ confirmText }}</span>
          <button
            type="button"
            class="t-thread-list__confirm t-thread-list__confirm--yes"
            @click="confirmDelete(thread.id)"
          >{{ t.common.yes }}</button>
          <button
            type="button"
            class="t-thread-list__confirm"
            @click="cancelDelete"
          >{{ t.common.no }}</button>
        </template>
        <input
          v-else-if="renamingId === thread.id"
          :ref="bindRenameInput"
          v-model="renameText"
          class="t-thread-list__rename"
          :aria-label="t.recents.rename"
          maxlength="200"
          @keydown="onRenameKeydown($event, thread)"
          @blur="commitRename(thread)"
        />
        <template v-else>
          <button
            type="button"
            class="t-thread-list__select"
            :aria-current="isHighlighted(thread) ? 'true' : undefined"
            :aria-busy="thread.id === openingThreadId ? 'true' : undefined"
            v-tooltip="rowTooltip(thread)"
            @click="emit('select', thread.id)"
          >
            <slot
              name="row"
              :thread="thread"
              :opening="thread.id === openingThreadId"
              :icon="iconOf(thread)"
            >
              <!-- The origin is drawn at the row's end, outside this button;
                   its label is read here, before the title, so the row is
                   announced as "<origin> <title>". -->
              <span v-if="iconOf(thread)?.label" class="sr-only">{{ iconOf(thread)!.label }}</span>
              <!-- A long title scrolls to its end under the pointer, and stays
                   revealed while this row's menu is open. -->
              <span v-title-reveal="menuOpenId === thread.id" class="t-thread-list__title">{{ thread.title }}</span>
              <span v-if="thread.awaitingOwner || thread.running || thread.unread" class="sr-only">{{ thread.awaitingOwner ? t.recents.threadAwaitingOwner : thread.running ? t.recents.threadRunning : t.recents.threadUnread }}</span>
            </slot>
          </button>
          <!-- On a touch screen the "..." always shows: the state sits just before it. -->
          <TThreadStatus
            v-if="hasRowActions && !thread.pending"
            class="t-thread-list__touch-status"
            :awaiting="thread.awaitingOwner" :running="thread.running"
            :unread="thread.unread"
          />
          <!-- The row's end: at rest the conversation's state (running, unread) or
               else its origin icon, the "..." menu in the same place on hover,
               keyboard focus, an open menu or a touch screen; the spinner while
               the conversation opens. -->
          <span
            v-if="thread.id === openingThreadId || thread.awaitingOwner || thread.running || thread.unread || iconOf(thread) || (hasRowActions && !thread.pending)"
            class="t-thread-list__end"
            :class="{ 'has-menu': hasRowActions && !thread.pending && thread.id !== openingThreadId }"
          >
            <Icon
              v-if="thread.id === openingThreadId"
              icon="lucide:loader-circle"
              class="t-thread-list__spinner is-spinning"
              aria-hidden="true"
            />
            <template v-else>
              <TThreadStatus
                v-if="thread.awaitingOwner || thread.running || thread.unread"
                class="t-thread-list__icon"
                :awaiting="thread.awaitingOwner" :running="thread.running"
                :unread="thread.unread"
              />
              <TThreadIcon
                v-else-if="iconOf(thread)"
                class="t-thread-list__icon"
                :spec="iconOf(thread)!"
                decorative
              />
              <TActionMenu
                v-if="hasRowActions && !thread.pending"
                :items="rowItems(thread)"
                :label="t.recents.moreActions"
                @update:open="(open) => onRowMenuOpen(thread.id, open)"
                @select="(action) => onRowAction(thread, action)"
              >
                <template #trigger="{ toggle, attrs }">
                  <button
                    type="button"
                    class="t-thread-list__row-act"
                    v-bind="attrs"
                    :aria-label="t.recents.moreActions"
                    @click="toggle"
                  >
                    <Icon icon="lucide:ellipsis" />
                  </button>
                </template>
              </TActionMenu>
            </template>
          </span>
        </template>
      </div>
    </template>

    <button
      v-if="hasMore"
      type="button"
      class="t-thread-list__more"
      :disabled="loadingMore"
      @click="emit('load-more')"
    >
      <Icon :icon="loadingMore ? 'lucide:loader-circle' : 'lucide:chevron-down'" :class="{ 'is-spinning': loadingMore }" />
      <span>{{ t.chat.loadMoreThreads }}</span>
    </button>

    <template #after>
      <slot name="after" />
    </template>
  </TSidebarSection>
</template>

<style scoped>
.t-thread-list__empty {
  padding: 6px 9px;
  font-size: var(--tnzi-ai-font-size-sm);
  color: var(--tnzi-ai-text-tertiary);
}
.t-thread-list__group {
  /* A date sub-heading inside the list (Today, Yesterday): one level below
     the list's own heading, so smaller, in the heading colour. */
  padding: 10px 9px 4px;
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 16px;
  color: var(--tnzi-ai-sidebar-heading);
}
.t-thread-list__more {
  display: flex;
  align-items: center;
  gap: 8px;
  height: 32px;
  padding: 0 9px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  cursor: pointer;
}
.t-thread-list__more:hover:not(:disabled) { background: var(--tnzi-ai-sidebar-hover); }
.t-thread-list__more:disabled { cursor: default; opacity: var(--tnzi-ai-disabled-opacity); }
.t-thread-list__more .is-spinning,
.t-thread-list__spinner.is-spinning { animation: t-thread-list-spin 1s linear infinite; }
@keyframes t-thread-list-spin { to { transform: rotate(360deg); } }

.t-thread-list__row {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
  /* Row tokens: a shell sets touch sizes on a phone (see TChatApp). */
  height: var(--tnzi-ai-row-height, 32px);
  padding: 0 9px;
  border: none;
  background: transparent;
  border-radius: var(--tnzi-ai-radius-control);
  /* The nav entries' colour: against the lighter heading above, colour is
     what tells a row from a heading. */
  color: var(--tnzi-ai-text);
  font-family: inherit;
  font-size: var(--tnzi-ai-row-font-size, 14px);
  cursor: pointer;
  text-align: left;
  min-width: 0;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-thread-list__row:hover,
.t-thread-list__row.is-menu-open { background: var(--tnzi-ai-sidebar-hover); }
/* The open conversation is marked by its background alone, as the nav rows
   above it are: no edge bar. */
.t-thread-list__row.is-active {
  /* The hover fill, not the nav's selected one: a long list of titles reads
     quieter with the open one only lifted, and colour and weight stay the
     row's own (no brand tint). `aria-current` on the button says which. */
  background: var(--tnzi-ai-sidebar-hover);
}
.t-thread-list__select {
  display: flex;
  align-items: center;
  gap: 12px;
  flex: 1;
  min-width: 0;
  height: 100%;
  border: none;
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
  padding: 0;
}
/* The row's end: one box the size of the "..." button, in which the origin
   icon, the "..." button and the opening spinner are stacked in the same cell,
   so whichever shows sits in the same place. */
.t-thread-list__end {
  flex-shrink: 0;
  display: grid;
  place-items: center;
  width: var(--tnzi-ai-row-action-size, 24px);
  height: var(--tnzi-ai-row-action-size, 24px);
  margin-right: -5px;
}
.t-thread-list__end > * {
  grid-area: 1 / 1;
}
/* Hidden until the row is hovered or something in it has keyboard focus, so a
   long list is not a column of buttons; on a touch screen there is no hover,
   so it always shows. */
.t-thread-list__row-act {
  width: var(--tnzi-ai-row-action-size, 24px);
  height: var(--tnzi-ai-row-action-size, 24px);
  border: none;
  background: none;
  color: var(--tnzi-ai-text-tertiary);
  border-radius: var(--tnzi-ai-control-radius-tiny);
  cursor: pointer;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: var(--tnzi-ai-font-size-lg);
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-thread-list__row:hover .t-thread-list__row-act,
.t-thread-list__row:has(:focus-visible) .t-thread-list__row-act,
.t-thread-list__row.is-menu-open .t-thread-list__row-act {
  opacity: 1;
}
@media (hover: none) {
  .t-thread-list__row-act {
    opacity: 1;
  }
}
/* The origin icon gives way to the "..." wherever that shows. Not clickable, so
   a click at the row's end reaches the "..." under it, or nothing. */
.t-thread-list__icon {
  pointer-events: none;
  transition: opacity var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-thread-list__row:hover .has-menu .t-thread-list__icon,
.t-thread-list__row:has(:focus-visible) .has-menu .t-thread-list__icon,
.t-thread-list__row.is-menu-open .has-menu .t-thread-list__icon {
  opacity: 0;
}
@media (hover: none) {
  .has-menu .t-thread-list__icon {
    opacity: 0;
  }
}
.t-thread-list__touch-status { display: none; }
@media (hover: none) {
  .t-thread-list__touch-status { display: block; margin-right: -6px; }
}
.t-thread-list__row-act:hover,
.t-thread-list__row.is-menu-open .t-thread-list__row-act {
  /* Over the row's own hover fill, so the two add up to the selected wash. */
  background: var(--tnzi-ai-sidebar-hover);
  color: var(--tnzi-ai-text);
}
.t-thread-list__spinner {
  width: 16px;
  height: 16px;
  color: var(--tnzi-ai-text-tertiary);
}
.t-thread-list__rename {
  flex: 1;
  min-width: 0;
  height: 26px;
  margin: 0 -6px;
  padding: 0 6px;
  border: 1px solid var(--tnzi-ai-border-strong);
  border-radius: var(--tnzi-ai-control-radius-tiny);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 400;
  outline: none;
}
.t-thread-list__confirm-label {
  flex: 1;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-tertiary);
}
.t-thread-list__confirm {
  flex-shrink: 0;
  border: none;
  background: none;
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 600;
  padding: 2px 6px;
  border-radius: var(--tnzi-ai-radius-inner);
  cursor: pointer;
  color: var(--tnzi-ai-text-secondary);
}
.t-thread-list__confirm:hover {
  background: var(--tnzi-ai-sidebar-hover);
}
.t-thread-list__confirm--yes {
  color: var(--tnzi-ai-danger);
}
.t-thread-list__confirm--yes:hover {
  background: var(--tnzi-ai-danger-soft);
}
.t-thread-list__title {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
</style>
