<script setup lang="ts">
/**
 * @experimental
 * TRecentsPage - every conversation, as a content page (`TContentPage`, the
 * `default` width): the toolbar holds Active / Archived (`TSegmented`, icons
 * only on a narrow screen) on the left, and on the right the search
 * (`TToolbarSearch`) and, with `showNewChat`, the page's one primary button,
 * New chat. Below it one `TListItem` per conversation with when the user last
 * wrote in it ("5 hours ago", "4 days ago", then a date), in the list's order
 * (awaiting the user, then running, then the rest; `compareThreads`), more
 * loading as the list is scrolled (`TListFooter`).
 *
 * The view and the search are in the address (`?status=archived`, `?q=...`,
 * replaced rather than pushed), so a reload or a shared link shows the same
 * list; `address: false` keeps them out of it.
 *
 * `TChatApp` shows it for `view === 'recents'` (the sidebar's View all) when it
 * has a `recents` controller; use it directly in a page of your own the same
 * way. The data and the actions come from the controller
 * (`useChatThreads().recents`); opening, deleting and starting a conversation
 * go out as events, because those also change the conversation on screen,
 * which the shell owns.
 *
 * A row opens on click. An unread reply sets its title in the heavier weight
 * with a dot; an archived conversation is faded (`ended`). The sidebar's origin
 * icon (`threadIcon`) leads the row, every title starting at the same x (when
 * no row on the page has one, there is no icon column at all); a
 * conversation awaiting the user or running shows that beside its time
 * (`TThreadStatus`). "..." holds rename (in place), archive / unarchive and
 * delete (confirmed in place). With `selectable` each row has a checkbox and
 * the checked ones get a bar at the bottom: archive or unarchive them, delete
 * them (after a confirmation).
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useDebounced } from '@tnzi/core/headless'
import { isImeComposing } from '@tnzi/core/utils'
import { formatAiMessage, useAiI18n } from '../../i18n/index'
import TActionMenu, { type ActionMenuItem } from '../overlay/TActionMenu.vue'
import { useConfirm } from '../overlay/confirm'
import TContentPage from '../layout/TContentPage.vue'
import TSegmented from '../layout/TSegmented.vue'
import type { SegmentedOption } from '../layout/page-toolbar'
import TToolbarSearch from '../layout/TToolbarSearch.vue'
import TList from '../layout/TList.vue'
import TListItem from '../layout/TListItem.vue'
import TListFooter from '../layout/TListFooter.vue'
import TSelectionBar from '../layout/TSelectionBar.vue'
import TButton from '../controls/TButton.vue'
import TIconButton from '../controls/TIconButton.vue'
import TEmptyState from '../controls/TEmptyState.vue'
import { formatRecentActivity, threadOrderTime, type RecentThreadsController } from '../../headless/recents'
import type { InfiniteListStatus } from '../../headless/useInfiniteList'
import { useViewportBelow } from '../../headless/useViewportBelow'
import { BREAKPOINTS } from '../../headless/content-narrow'
import type { ThreadItem } from './TThreadList.vue'
import TThreadIcon from './TThreadIcon.vue'
import TThreadStatus from './TThreadStatus.vue'
import { resolveThreadIcon, type ThreadIcon, type ThreadIconResolver } from './thread-icon'

type Status = 'active' | 'archived'

const props = withDefaults(
  defineProps<{
    controller: RecentThreadsController
    /**
     * A title line above the toolbar. None by default: inside `TChatApp` the
     * top bar already names the page. Also the list's accessible name.
     */
    title?: string
    /** The list's accessible name; `title`, else the locale's conversation-list label. */
    label?: string
    /** The conversation on screen, marked in the list. */
    activeThreadId?: string
    /**
     * Leave out conversations the product lists elsewhere (the same predicate it
     * applies to the sidebar's `threads`).
     */
    include?: (thread: ThreadItem) => boolean
    /** Delete in each row's menu, confirmed in place, and in the selection bar. */
    enableDelete?: boolean
    /** Inline delete prompt. Defaults to the current locale's. */
    confirmLabel?: string
    /** Maps a thread to the icon before its title, or null for none (see `TThreadList`). */
    threadIcon?: ThreadIconResolver
    /** The primary New chat button at the toolbar's end (emits `new-chat`). */
    showNewChat?: boolean
    /** Its words; the locale's "New chat" by default. */
    newChatLabel?: string
    newChatIcon?: string
    /** Checkboxes on the rows and the bar for what is checked. */
    selectable?: boolean
    /** Keep the view and the search in the address (`?status=`, `?q=`). */
    address?: boolean
  }>(),
  {
    title: undefined,
    label: undefined,
    activeThreadId: undefined,
    include: undefined,
    enableDelete: true,
    confirmLabel: undefined,
    threadIcon: undefined,
    showNewChat: false,
    newChatLabel: undefined,
    newChatIcon: 'lucide:square-pen',
    selectable: true,
    address: true,
  },
)

const emit = defineEmits<{
  /** Open a conversation. */
  select: [threadId: string]
  /** Delete a conversation (after the confirmation); once for each of several checked ones. */
  delete: [threadId: string]
  /** The New chat button (`showNewChat`). */
  'new-chat': []
}>()

const t = useAiI18n()
const confirm = useConfirm()
/* On a phone the chevron gives its room to the title (the row still opens). */
const phone = useViewportBelow(BREAKPOINTS.narrow)
const page = props.controller.page

const listLabel = computed(() => props.label ?? props.title ?? t.value.chat.threadsLabel)
const confirmText = computed(() => props.confirmLabel ?? t.value.chat.deleteConfirm)
const rows = computed(() => (props.include ? page.threads.value.filter(props.include) : page.threads.value))
/* Every loaded page goes through the resolver: `rows` holds them all. */
const icons = computed(() => new Map(rows.value.map((thread) => [thread.id, resolveThreadIcon(props.threadIcon, thread, t.value.chat.forkedConversation)])))
/* The icon column is kept only while some row on the page has an icon. */
const anyIcon = computed(() => [...icons.value.values()].some(Boolean))
const iconOf = (thread: ThreadItem): ThreadIcon | null => icons.value.get(thread.id) ?? null

// ---------------------------------------------------------------- the address

const STATUS_PARAM = 'status'
const SEARCH_PARAM = 'q'

function readAddress(): { status: Status; keyword: string } {
  if (!props.address || typeof window === 'undefined') return { status: page.status.value, keyword: page.keyword.value }
  const params = new URL(window.location.href).searchParams
  return {
    status: params.get(STATUS_PARAM) === 'archived' ? 'archived' : 'active',
    keyword: params.get(SEARCH_PARAM) ?? '',
  }
}

/* Replaced, not pushed: switching the view is not a step back can undo. */
function writeAddress(status: Status, keyword: string): void {
  if (!props.address || typeof window === 'undefined') return
  const url = new URL(window.location.href)
  if (status === 'archived') url.searchParams.set(STATUS_PARAM, status)
  else url.searchParams.delete(STATUS_PARAM)
  if (keyword) url.searchParams.set(SEARCH_PARAM, keyword)
  else url.searchParams.delete(SEARCH_PARAM)
  if (url.href !== window.location.href) window.history.replaceState(window.history.state, '', url.href)
  written = url.href
}
let written: string | null = null

/* Leaving the page leaves its parameters behind too, unless the address is
   already another page's (a router navigation), whose parameters are its own. */
onBeforeUnmount(() => {
  if (written !== null && typeof window !== 'undefined' && window.location.href === written) writeAddress('active', '')
})

// ---------------------------------------------------------------- loading

/* Pages loaded since the last change of view or search, for the footer's
   "that is everything" (said only after more than one). */
const pages = ref(1)

async function open(status: Status, keyword: string): Promise<void> {
  pages.value = 1
  checked.value = []
  if (keyword !== page.keyword.value) {
    if (status !== page.status.value) await page.setStatus(status)
    await page.search(keyword)
  } else if (status !== page.status.value) {
    await page.setStatus(status)
  } else {
    await page.load()
  }
}

onMounted(() => {
  const start = readAddress()
  applied = start.keyword
  keyword.value = start.keyword
  void open(start.status, start.keyword)
})

async function loadMore(): Promise<void> {
  if (!page.hasMore.value || page.loadingMore.value) return
  await page.loadMore()
  pages.value += 1
}

const footerStatus = computed<InfiniteListStatus>(() =>
  page.loadingMore.value ? 'loading' : page.hasMore.value ? 'idle' : 'done',
)

// ---------------------------------------------------------------- view + search

const statusOptions = computed<SegmentedOption<Status>[]>(() => [
  { value: 'active', label: t.value.recents.statusActive, icon: 'lucide:message-square' },
  { value: 'archived', label: t.value.recents.statusArchived, icon: 'lucide:archive' },
])

const status = computed<Status>({
  get: () => page.status.value,
  set: (next) => {
    if (next === page.status.value) return
    writeAddress(next, applied)
    pages.value = 1
    checked.value = []
    void page.setStatus(next)
  },
})

const keyword = ref('')
/* The search the list was last asked for (the field may be ahead of it while
   the debounce waits). */
let applied = ''
function applySearch(value: string): void {
  applied = value
  writeAddress(page.status.value, value)
  pages.value = 1
  checked.value = []
  void page.search(value)
}
const runSearch = useDebounced((value: string) => applySearch(value.trim()), 300)
watch(keyword, (value) => {
  const next = value.trim()
  if (next === applied) {
    runSearch.cancel()
    return
  }
  /* Emptied (the clear button, Escape): at once, no reason to wait. */
  if (next === '') {
    runSearch.cancel()
    applySearch('')
    return
  }
  runSearch(value)
})

function clearSearch(): void {
  keyword.value = ''
}

const emptyText = computed(() => {
  if (page.keyword.value) return t.value.chat.noThreadsFound
  return page.status.value === 'archived' ? t.value.recents.emptyArchived : t.value.recents.emptyActive
})

// ---------------------------------------------------------------- rows

const now = ref(new Date())
/* The time the list is ordered by: when the user last wrote (or the creation). */
const activity = (thread: ThreadItem) => formatRecentActivity(threadOrderTime(thread), now.value, t.value.recents.dateLocale)

const isArchived = (thread: ThreadItem) => Boolean(thread.archived) || page.status.value === 'archived'

function rowItems(thread: ThreadItem): ActionMenuItem[] {
  const items: ActionMenuItem[] = [
    { id: 'rename', label: t.value.recents.rename, icon: 'lucide:pencil' },
    isArchived(thread)
      ? { id: 'unarchive', label: t.value.recents.unarchive, icon: 'lucide:archive-restore' }
      : { id: 'archive', label: t.value.recents.archive, icon: 'lucide:archive' },
  ]
  if (props.enableDelete) {
    items.push({ id: 'delete', label: t.value.recents.delete, icon: 'lucide:trash-2', danger: true, dividerBefore: true })
  }
  return items
}

const confirmingId = ref<string | null>(null)
const renamingId = ref<string | null>(null)
const renameText = ref('')
let renameInput: HTMLInputElement | null = null

function bindRenameInput(el: unknown): void {
  renameInput = el instanceof HTMLInputElement ? el : null
}

async function onRowAction(thread: ThreadItem, action: string): Promise<void> {
  if (action === 'rename') {
    confirmingId.value = null
    renamingId.value = thread.id
    renameText.value = thread.title
    await nextTick()
    renameInput?.focus()
    renameInput?.select()
  } else if (action === 'archive') {
    await props.controller.archive(thread.id)
  } else if (action === 'unarchive') {
    await props.controller.unarchive(thread.id)
  } else if (action === 'delete') {
    renamingId.value = null
    confirmingId.value = thread.id
  }
}

function commitRename(thread: ThreadItem): void {
  if (renamingId.value !== thread.id) return
  const title = renameText.value.trim()
  renamingId.value = null
  if (title && title !== thread.title) void props.controller.rename(thread.id, title)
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
  confirmingId.value = null
  emit('delete', id)
}

// ---------------------------------------------------------------- selection

const checked = ref<readonly string[]>([])
/* Only what is still listed counts (a checked row archived elsewhere drops out). */
const checkedRows = computed(() => rows.value.filter((thread) => checked.value.includes(thread.id)))

function setChecked(id: string, on: boolean): void {
  checked.value = on ? [...checked.value.filter((x) => x !== id), id] : checked.value.filter((x) => x !== id)
}

async function archiveChecked(): Promise<void> {
  const ids = checkedRows.value.map((thread) => thread.id)
  checked.value = []
  const act = page.status.value === 'archived' ? props.controller.unarchive : props.controller.archive
  for (const id of ids) await act(id)
}

async function deleteChecked(): Promise<void> {
  const ids = checkedRows.value.map((thread) => thread.id)
  if (ids.length === 0) return
  const yes = await confirm({
    title: formatAiMessage(t.value.recents.deleteMany, { count: ids.length }),
    message: t.value.recents.deleteManyText,
    confirmText: t.value.recents.delete,
    danger: true,
  })
  if (!yes) return
  checked.value = []
  for (const id of ids) emit('delete', id)
}
</script>

<template>
  <TContentPage
    class="t-recents-page"
    width="default"
    :title="title"
    :loading="page.loading.value && rows.length === 0"
    :empty="page.loaded.value && !page.loading.value && rows.length === 0"
  >
    <template #start="{ narrow }">
      <TSegmented v-model="status" :options="statusOptions" :label="t.recents.tabs" :icon-only="narrow" />
    </template>
    <template #end="{ narrow }">
      <TToolbarSearch
        v-model="keyword"
        :label="t.recents.search"
        :placeholder="t.recents.searchPlaceholder"
        :width="240"
        :input-attrs="{ 'data-recents-search': '' }"
      />
      <template v-if="showNewChat">
        <TIconButton v-if="narrow" :icon="newChatIcon" :label="newChatLabel ?? t.chat.newChat" data-recents-new @click="emit('new-chat')" />
        <TButton v-else variant="primary" :icon="newChatIcon" data-recents-new @click="emit('new-chat')">{{ newChatLabel ?? t.chat.newChat }}</TButton>
      </template>
    </template>

    <template #empty>
      <TEmptyState :art="page.keyword.value ? null : 'history'" :title="emptyText">
        <template v-if="page.keyword.value" #action>
          <TButton variant="secondary" data-recents-clear @click="clearSearch">{{ t.toolbar.clearSearch }}</TButton>
        </template>
      </TEmptyState>
    </template>

    <TList class="t-recents-page__list" :aria-label="listLabel">
      <template v-for="thread in rows" :key="thread.id">
        <div v-if="confirmingId === thread.id" class="t-recents-page__row t-recents-page__row--edit" role="listitem" data-recents-confirm>
          <span class="t-recents-page__confirm-label">{{ confirmText }}</span>
          <TButton variant="ghost" tone="danger" size="sm" data-recents-confirm-yes @click="confirmDelete(thread.id)">{{ t.common.yes }}</TButton>
          <TButton variant="ghost" size="sm" @click="confirmingId = null">{{ t.common.no }}</TButton>
        </div>
        <div v-else-if="renamingId === thread.id" class="t-recents-page__row t-recents-page__row--edit" role="listitem">
          <input
            :ref="bindRenameInput"
            v-model="renameText"
            class="t-recents-page__rename"
            :aria-label="t.recents.rename"
            maxlength="200"
            @keydown="onRenameKeydown($event, thread)"
            @blur="commitRename(thread)"
          />
        </div>
        <TListItem
          v-else
          class="t-recents-page__row"
          :title="thread.title"
          clickable
          :chevron="!phone"
          :selected="thread.id === activeThreadId"
          :unread="thread.unread"
          :ended="isArchived(thread) && page.status.value !== 'archived'"
          :selectable="selectable"
          :checked="checked.includes(thread.id)"
          :data-thread-id="thread.id"
          @update:checked="(on) => setChecked(thread.id, on)"
          @select="emit('select', thread.id)"
        >
          <!-- Given to every row while any row has an icon, so every title starts
               at the same x; with none, no empty column. -->
          <template v-if="anyIcon" #prefix>
            <span class="t-recents-page__lead">
              <TThreadIcon v-if="iconOf(thread)" class="t-recents-page__icon" :spec="iconOf(thread)!" />
            </span>
          </template>
          <template #meta>
            <TThreadStatus
              v-if="thread.awaitingOwner || thread.running"
              :awaiting="thread.awaitingOwner"
              :running="thread.running"
            />
            <span v-if="thread.awaitingOwner || thread.running" class="sr-only">{{ thread.awaitingOwner ? t.recents.threadAwaitingOwner : t.recents.threadRunning }}</span>
            <span class="t-recents-page__time">{{ activity(thread) }}</span>
          </template>
          <template #actions>
            <TActionMenu
              :items="rowItems(thread)"
              :label="t.recents.moreActions"
              @select="(action) => onRowAction(thread, action)"
            >
              <template #trigger="{ toggle, attrs }">
                <TIconButton
                  icon="lucide:ellipsis"
                  :label="t.recents.moreActions"
                  size="tiny"
                  class="t-recents-page__row-act"
                  v-bind="attrs"
                  @click="toggle"
                />
              </template>
            </TActionMenu>
          </template>
        </TListItem>
      </template>
    </TList>

    <TListFooter :status="footerStatus" :pages="pages" @load-more="loadMore" />

    <template #selection>
      <TSelectionBar :count="checkedRows.length" @clear="checked = []">
        <TButton
          variant="secondary"
          :icon="status === 'archived' ? 'lucide:archive-restore' : 'lucide:archive'"
          data-recents-archive-checked
          @click="archiveChecked"
        >
          {{ status === 'archived' ? t.recents.unarchive : t.recents.archive }}
        </TButton>
        <TButton v-if="enableDelete" variant="ghost" tone="danger" icon="lucide:trash-2" data-recents-delete-checked @click="deleteChecked">
          {{ t.recents.delete }}
        </TButton>
      </TSelectionBar>
    </template>
  </TContentPage>
</template>

<style scoped>
.t-recents-page__time {
  flex-shrink: 0;
  white-space: nowrap;
}
.t-recents-page__lead {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 16px;
}
.t-recents-page__icon {
  --t-thread-icon-box: 16px;
}
/* The rename field and the delete prompt take a row's place, at its height. */
.t-recents-page__row--edit {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-height: var(--tnzi-ai-row-height-md, 40px);
  padding: 0 var(--tnzi-ai-pad-sm);
}
.t-recents-page__rename {
  flex: 1;
  min-width: 0;
  height: var(--tnzi-ai-height-md);
  padding: 0 var(--tnzi-ai-pad-sm);
  border: 1px solid var(--tnzi-ai-border-strong);
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font: inherit;
  font-size: var(--tnzi-ai-font-size-md);
  outline: none;
}
.t-recents-page__rename:focus {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-recents-page__confirm-label {
  flex: 1;
  font-size: var(--tnzi-ai-font-size-md);
  color: var(--tnzi-ai-text-secondary);
}
</style>
