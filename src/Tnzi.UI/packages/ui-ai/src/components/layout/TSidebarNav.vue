<script setup lang="ts">
/**
 * @experimental
 * TSidebarNav - grouped navigation list for a sidebar.
 *
 * Renders N groups, each optionally titled, collapsible, and carrying its own
 * header actions. A group with no `label` renders as a bare run of items,
 * which is how a product's primary nav sits above its titled sections without
 * a heading of its own.
 *
 * A row may also carry one trailing action (`NavItem.action`), a quick action
 * such as "create" on a "Projects" row: it emits `item-action`, never `select`.
 *
 * Collapse state is owned here and keyed by group id, so a consumer wiring a
 * nav does not have to hold a map of booleans it never reads. With
 * `storageKey` it is remembered in localStorage across reloads (`TChatApp`
 * passes one derived from its `sidebarStorageKey`).
 *
 * An `inline` group has no heading: it is one more row of the run above it
 * (its icon, its label, a chevron) that opens its entries in place below it,
 * with no section gap of its own. That is how a "More" of put-away entries
 * costs one row instead of a section.
 *
 * A collapsed group sums up its items' badges on its heading, so a count
 * inside it is not lost from view: the counts added up (`99+` past 99), or a
 * dot when a badge is not a number, in the most urgent tone among them
 * (`danger`, then `warning`, else the quiet grey). Expanded, the heading shows
 * none: the items show their own.
 *
 * Groups marked `reorderable` let the person rearrange their entries: drag one
 * (a mouse or a pen) within its group or into another reorderable group, or
 * use its menu (a right click, the menu key or Shift+F10, a long press on a
 * touch screen): move up, move down, move to another group. Alt+Up / Alt+Down
 * move the focused entry at once. A `fixed` entry stays where it is and
 * nothing can be put across it ("New chat" at the top). Dropping on a
 * collapsed group's heading (or an inline group's row) puts the entry at its
 * end. The nav does not keep
 * the order: it emits `reorder` with the move (`NavMove`: the entry, the group
 * it leaves, the group it goes to and its index there) and shows the groups it
 * is given; `applyNavMove` makes the move on a page's groups. While dragging,
 * the entry stays in place, dimmed, and a line shows where it will land; there
 * is no sliding of the other rows, so nothing moves under
 * `prefers-reduced-motion` either. After a move a screen reader hears where
 * the entry is now ("Moved to position 3").
 *
 * @example
 * ```ts
 * const groups = [
 *   { id: 'main', items: [{ id: 'chat', label: 'Chat', icon: 'lucide:message-square', active: true }] },
 *   { id: 'projects', label: 'Projects', collapsible: true,
 *     actions: [{ id: 'new', icon: 'lucide:plus', label: 'New project' }],
 *     items: projects.map(p => ({ id: p.id, label: p.name, icon: 'lucide:folder' })) },
 * ]
 * ```
 */
import { computed, nextTick, onBeforeUnmount, ref, watch } from 'vue'
import {
  canApplyNavMove,
  dropIndexAt,
  isNavItemMovable,
  navMoveChoices,
  type NavMove,
} from '../../headless/nav-reorder'
import TContextMenu from '../overlay/TContextMenu.vue'
import TMenuItem from '../overlay/TMenuItem.vue'
import {
  formatNavCount,
  readCollapsedGroups,
  summarizeNavBadges,
  writeCollapsedGroups,
  type NavGroupSummary,
} from '../../headless/nav-group-summary'
import { Icon } from '@iconify/vue'
import { useAiI18n, formatAiMessage } from '../../i18n/index'
import { vTitleReveal } from '../../headless/title-reveal'
import { vIconMotion, type IconMotion } from '../../headless/icon-motion'
import { vTooltip } from '../../headless/tooltip'

export interface NavItem {
  readonly id: string
  readonly label: string
  readonly icon?: string
  /**
   * A one-shot motion of the icon when the pointer enters the row (and on
   * keyboard focus): `ring` / `hop` / `tilt` / `spin` / `pop`. Pick the one
   * that matches the icon's meaning; unset means a still icon.
   */
  readonly iconMotion?: IconMotion
  readonly active?: boolean
  /** Trailing count or tag. */
  readonly badge?: string | number
  /**
   * How much the badge asks for: unset is the quiet grey count (informational);
   * `'warning'` an amber pill (something waits, not urgent); `'danger'` a red one
   * (something needs the person now). The collapsed rail shows a toned badge on
   * the item's icon; an untoned one stays out of it, as before.
   */
  readonly badgeTone?: NavBadgeTone
  /**
   * A quick action at the row's right end (e.g. a "+" that creates a project
   * without opening the Projects page first). It shows while the row is
   * hovered or holds keyboard focus, and always on a touch screen; the badge
   * gives way while it shows. Clicking it emits `item-action`, never `select`.
   * The collapsed rail does not show it.
   */
  readonly action?: NavItemAction
  /**
   * In a `reorderable` group: the entry keeps its place. It cannot be dragged
   * or moved, and nothing can be put across it.
   */
  readonly fixed?: boolean
}

/** How loudly a nav item's badge asks for attention (see `NavItem.badgeTone`). */
export type NavBadgeTone = 'danger' | 'warning'

/** The icon button at the end of a nav row. `label` is its accessible name and tooltip. */
export interface NavItemAction {
  readonly id: string
  readonly icon: string
  readonly label: string
}

/** Icon button rendered in a group's header row. */
export interface NavGroupAction {
  readonly id: string
  readonly icon: string
  readonly label: string
}

export interface NavGroup {
  readonly id: string
  /** Heading text. Omit for an untitled run of items. */
  readonly label?: string
  readonly items: readonly NavItem[]
  /** Clicking the heading toggles the item list. Requires `label`. */
  readonly collapsible?: boolean
  /**
   * Drawn as one row of the run above it rather than as a titled section: a
   * row with `icon`, `label` and a chevron that toggles the entries below it
   * (a disclosure, `aria-expanded`), and no section gap before it. Implies
   * `collapsible`; requires `label`.
   */
  readonly inline?: boolean
  /** The icon of an `inline` group's row. */
  readonly icon?: string
  /** Start collapsed. Only meaningful with `collapsible`. */
  readonly defaultCollapsed?: boolean
  readonly actions?: readonly NavGroupAction[]
  /** The person can rearrange its entries, and move them to and from other reorderable groups. */
  readonly reorderable?: boolean
  /** The menu entry that moves an entry into this group ("Move to More"); by default "Move to {label}". */
  readonly moveHereLabel?: string
}

const props = withDefaults(
  defineProps<{
    groups?: ReadonlyArray<NavGroup>
    /** localStorage key the collapsed groups are remembered under (by group id); unset or `null` keeps them in memory. */
    storageKey?: string | null
  }>(),
  {
    groups: () => [],
    storageKey: null,
  },
)

const emit = defineEmits<{
  select: [item: NavItem, group: NavGroup]
  'group-action': [groupId: string, actionId: string]
  'item-action': [itemId: string, actionId: string]
  'group-toggle': [groupId: string, collapsed: boolean]
  /** An entry was dragged or moved to a new place; apply it and pass the new groups back. */
  reorder: [move: NavMove]
}>()

const t = useAiI18n()

/* Seeded lazily rather than from a watcher on `groups`: a group added later
   should start from its own `defaultCollapsed`, and re-seeding the whole map
   on every list change would discard what the user had toggled. */
const collapsedOverrides = ref<Record<string, boolean>>(readCollapsedGroups(props.storageKey))

function isCollapsed(group: NavGroup): boolean {
  const override = collapsedOverrides.value[group.id]
  return override ?? group.defaultCollapsed ?? false
}

const canCollapse = (group: NavGroup): boolean => Boolean(group.collapsible || group.inline)

function toggleGroup(group: NavGroup): void {
  if (!canCollapse(group)) return
  const next = !isCollapsed(group)
  collapsedOverrides.value = { ...collapsedOverrides.value, [group.id]: next }
  writeCollapsedGroups(props.storageKey, collapsedOverrides.value)
  emit('group-toggle', group.id, next)
}

/* Only a collapsed group sums up its badges; open, its items show their own. */
function summaryOf(group: NavGroup): NavGroupSummary | null {
  return canCollapse(group) && isCollapsed(group) ? summarizeNavBadges(group.items) : null
}

const summaries = computed(() => {
  const map = new Map<string, NavGroupSummary>()
  for (const group of props.groups) {
    const summary = summaryOf(group)
    if (summary) map.set(group.id, summary)
  }
  return map
})

function toggleLabel(group: NavGroup): string {
  const template = isCollapsed(group)
    ? t.value.sidebar.expandGroup
    : t.value.sidebar.collapseGroup
  const name = formatAiMessage(template, { group: group.label ?? '' })
  const summary = summaries.value.get(group.id)
  if (!summary) return name
  const extra = summary.count !== null
    ? formatAiMessage(t.value.sidebar.groupBadgeCount, { count: summary.count })
    : t.value.sidebar.groupBadgeDot
  return `${name}, ${extra}`
}

/* Header action buttons live inside the (button) heading when the group is
   collapsible, so their clicks must not also toggle it. */
function onGroupAction(group: NavGroup, actionId: string, event: MouseEvent): void {
  event.stopPropagation()
  emit('group-action', group.id, actionId)
}

/* ── Rearranging ───────────────────────────────────────────────────────── */

const navEl = ref<HTMLElement | null>(null)
const menu = ref<InstanceType<typeof TContextMenu> | null>(null)
const menuItemId = ref<string | null>(null)
const announcement = ref('')
const draggingId = ref<string | null>(null)
const drop = ref<{ move: NavMove; top: number; heading: string | null } | null>(null)

const hasReorderable = computed(() => props.groups.some((g) => g.reorderable))
const movable = (item: NavItem) => hasReorderable.value && isNavItemMovable(props.groups, item.id)
const menuItem = computed(() => {
  for (const group of props.groups) {
    const item = group.items.find((i) => i.id === menuItemId.value)
    if (item) return item
  }
  return null
})
const menuChoices = computed(() => (menuItemId.value ? navMoveChoices(props.groups, menuItemId.value) : null))

function groupName(group: NavGroup): string {
  return group.label ?? ''
}
function moveHereText(groupId: string): string {
  const group = props.groups.find((g) => g.id === groupId)
  if (!group) return ''
  return group.moveHereLabel ?? formatAiMessage(t.value.sidebar.moveToGroup, { group: groupName(group) })
}

/* The words a screen reader hears after a move, from the move itself (the
   page has not passed the new groups back yet). */
function announce(move: NavMove): void {
  const position = move.index + 1
  const to = props.groups.find((g) => g.id === move.toGroupId)
  announcement.value =
    move.fromGroupId === move.toGroupId || !to?.label
      ? formatAiMessage(t.value.sidebar.movedTo, { position })
      : formatAiMessage(t.value.sidebar.movedToGroup, { group: to.label, position })
}

/* Focus follows a keyboard move: the row is re-rendered in its new place. */
let refocus: string | null = null
function commit(move: NavMove, keepFocus: boolean): void {
  if (!canApplyNavMove(props.groups, move)) return
  refocus = keepFocus ? move.itemId : null
  announce(move)
  emit('reorder', move)
}
watch(
  () => props.groups,
  () => {
    if (!refocus) return
    const id = refocus
    refocus = null
    void nextTick(() => {
      navEl.value?.querySelector<HTMLElement>(`[data-nav-item="${CSS.escape(id)}"] .t-sidebar-nav__item, button[data-nav-item="${CSS.escape(id)}"]`)?.focus()
    })
  },
  { flush: 'post' },
)

function openMenu(item: NavItem, event: MouseEvent | { x: number; y: number }): void {
  if (!movable(item)) return
  menuItemId.value = item.id
  menu.value?.openAt(event)
}
function onContextMenu(item: NavItem, event: MouseEvent): void {
  if (!movable(item)) return
  openMenu(item, event)
}
function choose(move: NavMove | null, close: () => void): void {
  close()
  if (move) commit(move, true)
}

function onRowKeydown(item: NavItem, event: KeyboardEvent): void {
  if (!event.altKey || (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') || !movable(item)) return
  const choices = navMoveChoices(props.groups, item.id)
  const move = event.key === 'ArrowUp' ? choices.up : choices.down
  event.preventDefault()
  if (move) commit(move, true)
}

/* Pointer: a mouse or pen drags once it has moved a few pixels; a finger
   held still opens the menu instead (a drag would fight the scroll). */
const DRAG_THRESHOLD = 4
const LONG_PRESS_MS = 500
let press: { item: NavItem; groupId: string; x: number; y: number; pointerId: number; el: HTMLElement } | null = null
let longPress: ReturnType<typeof setTimeout> | null = null
let swallowClick = false

function onRowPointerDown(item: NavItem, group: NavGroup, event: PointerEvent): void {
  if (event.button !== 0 || !movable(item)) return
  press = { item, groupId: group.id, x: event.clientX, y: event.clientY, pointerId: event.pointerId, el: event.currentTarget as HTMLElement }
  if (event.pointerType === 'touch') {
    longPress = setTimeout(() => {
      longPress = null
      swallowClick = true
      openMenu(item, { x: press?.x ?? event.clientX, y: press?.y ?? event.clientY })
      press = null
    }, LONG_PRESS_MS)
  }
  window.addEventListener('pointermove', onPointerMove)
  window.addEventListener('pointerup', onPointerUp)
  window.addEventListener('pointercancel', cancelDrag)
}

function onPointerMove(event: PointerEvent): void {
  if (!press || event.pointerId !== press.pointerId) return
  const moved = Math.hypot(event.clientX - press.x, event.clientY - press.y)
  if (event.pointerType === 'touch') {
    if (moved > 8) cancelDrag()
    return
  }
  if (!draggingId.value) {
    if (moved < DRAG_THRESHOLD) return
    draggingId.value = press.item.id
    window.addEventListener('keydown', onDragKeydown)
    document.body.style.cursor = 'grabbing'
  }
  event.preventDefault()
  drop.value = dropAt(event.clientX, event.clientY)
}

/* Where the pointer would drop the dragged entry: the reorderable group under
   it (its rows, or its heading when it is collapsed) and the index there. */
function dropAt(x: number, y: number): { move: NavMove; top: number; heading: string | null } | null {
  const root = navEl.value
  if (!root || !press) return null
  const base = root.getBoundingClientRect()
  for (const groupEl of Array.from(root.querySelectorAll<HTMLElement>('[data-nav-group]'))) {
    const group = props.groups.find((g) => g.id === groupEl.dataset.navGroup)
    if (!group?.reorderable) continue
    const box = groupEl.getBoundingClientRect()
    if (y < box.top || y > box.bottom || x < box.left || x > box.right) continue
    const from = press.groupId
    if (isCollapsed(group) || group.items.length === 0) {
      const index = from === group.id ? group.items.length - 1 : group.items.length
      const move = { itemId: press.item.id, fromGroupId: from, toGroupId: group.id, index }
      return canApplyNavMove(props.groups, move) ? { move, top: box.bottom - base.top, heading: group.id } : null
    }
    const rows = Array.from(groupEl.querySelectorAll<HTMLElement>('[data-nav-item]')).filter((el) => el.dataset.navItem !== press!.item.id)
    const rects = rows.map((el) => el.getBoundingClientRect())
    const index = dropIndexAt(rects, y)
    const move = { itemId: press.item.id, fromGroupId: from, toGroupId: group.id, index }
    if (!canApplyNavMove(props.groups, move)) return null
    const edge = index < rects.length ? rects[index]!.top - 1 : rects[rects.length - 1]!.bottom
    return { move, top: edge - base.top, heading: null }
  }
  return null
}

function onPointerUp(event: PointerEvent): void {
  if (press && event.pointerId !== press.pointerId) return
  const target = draggingId.value ? drop.value : null
  if (draggingId.value) swallowClick = true
  cancelDrag()
  if (target) commit(target.move, false)
}

function onDragKeydown(event: KeyboardEvent): void {
  if (event.key === 'Escape') {
    event.preventDefault()
    swallowClick = true
    cancelDrag()
  }
}

function cancelDrag(): void {
  if (longPress) clearTimeout(longPress)
  longPress = null
  press = null
  if (draggingId.value) document.body.style.cursor = ''
  draggingId.value = null
  drop.value = null
  window.removeEventListener('pointermove', onPointerMove)
  window.removeEventListener('pointerup', onPointerUp)
  window.removeEventListener('pointercancel', cancelDrag)
  window.removeEventListener('keydown', onDragKeydown)
}
onBeforeUnmount(cancelDrag)

/* The click that ends a drag or a long press is not a visit. */
function onItemClick(item: NavItem, group: NavGroup): void {
  if (swallowClick) {
    swallowClick = false
    return
  }
  emit('select', item, group)
}
</script>

<template>
  <nav ref="navEl" class="t-sidebar-nav" :class="{ 'is-dragging': draggingId }">
    <div
      v-for="group in groups"
      :key="group.id"
      class="t-sidebar-nav__group"
      :class="{ 'is-drop-target': drop?.heading === group.id, 't-sidebar-nav__group--inline': group.inline && group.label }"
      :data-nav-group="group.id"
    >
      <!-- The sidebar's shared heading style (styles/index.css): the same
           heading as the conversation list's, told from the rows by colour. -->
      <!-- An inline group's row: the same row box as its entries, so it sits in
           the run above it at the same pitch. -->
      <button
        v-if="group.inline && group.label"
        type="button"
        class="t-sidebar-nav__item t-sidebar-nav__toggle"
        :aria-expanded="!isCollapsed(group)"
        :aria-label="toggleLabel(group)"
        data-nav-toggle
        @click="toggleGroup(group)"
      >
        <Icon v-if="group.icon" :icon="group.icon" class="t-sidebar-nav__item-icon" aria-hidden="true" />
        <span class="t-sidebar-nav__item-label">{{ group.label }}</span>
        <span
          v-if="summaries.get(group.id)"
          class="t-sidebar-nav__group-badge"
          :class="[
            summaries.get(group.id)!.count === null ? 't-sidebar-nav__group-badge--dot' : null,
            summaries.get(group.id)!.tone ? `t-sidebar-nav__item-badge--${summaries.get(group.id)!.tone}` : null,
          ]"
          :data-badge-tone="summaries.get(group.id)!.tone"
          data-group-badge
          aria-hidden="true"
        >{{ summaries.get(group.id)!.count !== null ? formatNavCount(summaries.get(group.id)!.count!) : '' }}</span>
        <Icon
          class="t-sidebar-nav__toggle-chevron"
          :class="{ 'is-open': !isCollapsed(group) }"
          icon="lucide:chevron-down"
          aria-hidden="true"
        />
      </button>
      <div v-else-if="group.label" class="t-sidebar-nav__head t-sidebar-heading">
        <component
          :is="group.collapsible ? 'button' : 'span'"
          :type="group.collapsible ? 'button' : undefined"
          class="t-sidebar-nav__head-label t-sidebar-heading__label"
          :class="{ 'is-collapsible': group.collapsible }"
          :aria-expanded="group.collapsible ? !isCollapsed(group) : undefined"
          :aria-label="group.collapsible ? toggleLabel(group) : undefined"
          @click="toggleGroup(group)"
        >
          <span>{{ group.label }}</span>
          <span
            v-if="summaries.get(group.id)"
            class="t-sidebar-nav__group-badge"
            :class="[
              summaries.get(group.id)!.count === null ? 't-sidebar-nav__group-badge--dot' : null,
              summaries.get(group.id)!.tone ? `t-sidebar-nav__item-badge--${summaries.get(group.id)!.tone}` : null,
            ]"
            :data-badge-tone="summaries.get(group.id)!.tone"
            data-group-badge
            aria-hidden="true"
          >{{ summaries.get(group.id)!.count !== null ? formatNavCount(summaries.get(group.id)!.count!) : '' }}</span>
          <Icon
            v-if="group.collapsible"
            class="t-sidebar-nav__chevron t-sidebar-heading__chevron"
            :class="{ 'is-collapsed': isCollapsed(group) }"
            icon="lucide:chevron-down"
          />
        </component>

        <div v-if="group.actions?.length" class="t-sidebar-nav__head-actions">
          <button
            v-for="action in group.actions"
            :key="action.id"
            type="button"
            class="t-sidebar-nav__head-action"
            :aria-label="action.label"
            @click="onGroupAction(group, action.id, $event)"
          >
            <Icon :icon="action.icon" />
          </button>
        </div>
      </div>

      <div v-show="!isCollapsed(group)" class="t-sidebar-nav__items">
        <slot name="items" :group="group">
          <template v-for="item in group.items" :key="item.id">
            <!-- A row with an action is a box holding two sibling buttons
                 (a button cannot contain another). The box is the hover host
                 for the icon motion and the title reveal, so moving onto the
                 action neither replays the one nor ends the other; the row
                 button marks itself for the keyboard-focus motion. -->
            <div
              v-if="item.action"
              v-icon-motion
              class="t-sidebar-nav__row"
              :class="{ 'is-dragged': draggingId === item.id }"
              data-title-reveal-host
              :data-nav-item="item.id"
              @pointerdown="onRowPointerDown(item, group, $event)"
              @contextmenu="onContextMenu(item, $event)"
            >
              <button
                type="button"
                class="t-sidebar-nav__item"
                data-icon-motion-focus
                :class="{ 'is-active': item.active }"
                :aria-current="item.active ? 'page' : undefined"
                @click="onItemClick(item, group)"
                @keydown="onRowKeydown(item, $event)"
              >
                <Icon
                  v-if="item.icon"
                  :icon="item.icon"
                  class="t-sidebar-nav__item-icon"
                  :data-icon-motion="item.iconMotion"
                />
                <span v-title-reveal class="t-sidebar-nav__item-label">{{ item.label }}</span>
                <!-- Room for the action, which is laid over it, so the label
                     never runs under the button and does not reflow when it
                     shows. The badge sits here and gives way to it. -->
                <span class="t-sidebar-nav__item-end">
                  <span
                    v-if="item.badge != null"
                    class="t-sidebar-nav__item-badge"
                    :class="item.badgeTone ? `t-sidebar-nav__item-badge--${item.badgeTone}` : undefined"
                    :data-badge-tone="item.badgeTone"
                  >
                    {{ item.badge }}
                  </span>
                </span>
              </button>
              <button
                v-tooltip="{ text: item.action.label, side: 'right' }"
                type="button"
                class="t-sidebar-nav__item-action"
                :aria-label="item.action.label"
                @click="emit('item-action', item.id, item.action.id)"
              >
                <Icon :icon="item.action.icon" aria-hidden="true" />
              </button>
            </div>
            <button
              v-else
              v-icon-motion
              type="button"
              class="t-sidebar-nav__item"
              data-title-reveal-host
              :class="{ 'is-active': item.active, 'is-dragged': draggingId === item.id }"
              :aria-current="item.active ? 'page' : undefined"
              :data-nav-item="item.id"
              @click="onItemClick(item, group)"
              @keydown="onRowKeydown(item, $event)"
              @pointerdown="onRowPointerDown(item, group, $event)"
              @contextmenu="onContextMenu(item, $event)"
            >
              <Icon
                v-if="item.icon"
                :icon="item.icon"
                class="t-sidebar-nav__item-icon"
                :data-icon-motion="item.iconMotion"
              />
              <span v-title-reveal class="t-sidebar-nav__item-label">{{ item.label }}</span>
              <span
                v-if="item.badge != null"
                class="t-sidebar-nav__item-badge"
                :class="item.badgeTone ? `t-sidebar-nav__item-badge--${item.badgeTone}` : undefined"
                :data-badge-tone="item.badgeTone"
              >
                {{ item.badge }}
              </span>
            </button>
          </template>
        </slot>
        <slot name="group-after" :group="group" />
      </div>
    </div>
    <!-- Where a dragged entry will land. -->
    <span
      v-if="drop && !drop.heading"
      class="t-sidebar-nav__drop-line"
      :style="{ top: `${drop.top}px` }"
      aria-hidden="true"
      data-nav-drop
    />
    <span class="sr-only" aria-live="polite" data-nav-announce>{{ announcement }}</span>
    <TContextMenu v-if="hasReorderable" ref="menu" :label="menuItem?.label ?? ''" width="sm">
      <template #default="{ close }">
        <template v-if="menuChoices">
          <TMenuItem icon="lucide:arrow-up" :disabled="!menuChoices.up" data-nav-move="up" @click="choose(menuChoices.up, close)">
            {{ t.sidebar.moveUp }}
          </TMenuItem>
          <TMenuItem icon="lucide:arrow-down" :disabled="!menuChoices.down" data-nav-move="down" @click="choose(menuChoices.down, close)">
            {{ t.sidebar.moveDown }}
          </TMenuItem>
          <TMenuItem
            v-for="move in menuChoices.toGroups"
            :key="move.toGroupId"
            icon="lucide:corner-down-right"
            :data-nav-move="move.toGroupId"
            @click="choose(move, close)"
          >
            {{ moveHereText(move.toGroupId) }}
          </TMenuItem>
        </template>
      </template>
    </TContextMenu>
  </nav>
</template>

<style scoped>
.t-sidebar-nav {
  position: relative;
  display: flex;
  flex-direction: column;
}
/* Rearranging: the dragged entry stays in place, dimmed; a line shows where
   it lands, or a collapsed group's heading lights up. No row slides. */
.t-sidebar-nav.is-dragging {
  cursor: grabbing;
  user-select: none;
}
.t-sidebar-nav .is-dragged {
  opacity: 0.4;
}
.t-sidebar-nav__drop-line {
  position: absolute;
  left: 12px;
  right: 12px;
  height: 2px;
  margin-top: -1px;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-accent);
  pointer-events: none;
}
.t-sidebar-nav__group.is-drop-target .t-sidebar-heading,
.t-sidebar-nav__group.is-drop-target .t-sidebar-nav__toggle {
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-sidebar-hover);
  box-shadow: inset 0 0 0 1px var(--tnzi-ai-accent);
}
.t-sidebar-nav__group {
  display: flex;
  flex-direction: column;
  /* The rows' own 1px gap, so a heading sits one row pitch above its first
     row (see `.t-sidebar-heading`). */
  gap: 1px;
  padding: 0 8px;
}
/* The sidebar's section gap above every group after the first, the same as
   above the conversation list's heading. */
.t-sidebar-nav__group + .t-sidebar-nav__group {
  margin-top: var(--tnzi-ai-sidebar-section-gap, 12px);
}
/* An inline group continues the run above it: the rows' 1px gap, no section
   gap, so its row costs exactly one row pitch. */
.t-sidebar-nav__group + .t-sidebar-nav__group.t-sidebar-nav__group--inline {
  margin-top: 1px;
}
/* Its row reads as a control, not a destination: muted, with a chevron that
   says it opens in place. */
.t-sidebar-nav__toggle {
  color: var(--tnzi-ai-text-secondary);
}
.t-sidebar-nav__toggle .t-sidebar-nav__item-icon {
  color: var(--tnzi-ai-text-tertiary);
}
.t-sidebar-nav__toggle .t-sidebar-nav__group-badge {
  margin-left: 0;
}
.t-sidebar-nav__toggle-chevron {
  flex-shrink: 0;
  width: 14px;
  height: 14px;
  color: var(--tnzi-ai-text-tertiary);
  transition: transform var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav__toggle-chevron.is-open {
  transform: rotate(180deg);
}
@media (prefers-reduced-motion: reduce) {
  .t-sidebar-nav__toggle-chevron {
    transition: none;
  }
}
/* The heading box, label and chevron are the shared `.t-sidebar-heading`
   style (styles/index.css); only the group actions are this component's. */
.t-sidebar-nav__head-actions {
  display: flex;
  align-items: center;
  gap: 2px;
  flex-shrink: 0;
}
.t-sidebar-nav__head-action {
  width: 20px;
  height: 20px;
  border: none;
  background: transparent;
  border-radius: var(--tnzi-ai-radius-inner);
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-md);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}
.t-sidebar-nav__head-action:hover {
  background: var(--tnzi-ai-sidebar-hover);
  color: var(--tnzi-ai-text);
}
.t-sidebar-nav__items {
  display: flex;
  flex-direction: column;
  gap: 1px;
}
.t-sidebar-nav__item {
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
  color: var(--tnzi-ai-text);
  font-family: inherit;
  font-size: var(--tnzi-ai-row-font-size, 14px);
  cursor: pointer;
  text-align: left;
  transition: background var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav__item:hover {
  background: var(--tnzi-ai-sidebar-hover);
}
/* Selected is a darker neutral wash and nothing else: the label and icon keep
   the row's colours and weight, so the brand colour never tints the sidebar. */
.t-sidebar-nav__item.is-active {
  background: var(--tnzi-ai-sidebar-selected);
}
.t-sidebar-nav__item-icon {
  width: var(--tnzi-ai-row-icon-size, 18px);
  height: var(--tnzi-ai-row-icon-size, 18px);
  font-size: var(--tnzi-ai-row-icon-size, 18px);
  flex-shrink: 0;
  color: var(--tnzi-ai-text-secondary);
}
.t-sidebar-nav__item-label {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-sidebar-nav__item-badge {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-font-size-2xs);
  color: var(--tnzi-ai-text-tertiary);
}
/* A collapsed group's summary on its heading, in the heading's line. */
.t-sidebar-nav__group-badge {
  flex-shrink: 0;
  margin-left: 6px;
  font-size: var(--tnzi-ai-font-size-2xs);
  font-weight: 500;
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
.t-sidebar-nav__group-badge--dot {
  width: 6px;
  min-width: 6px;
  height: 6px;
  padding: 0;
  border-radius: 50%;
  background: var(--tnzi-ai-text-tertiary);
}
.t-sidebar-nav__group-badge--dot.t-sidebar-nav__item-badge--danger,
.t-sidebar-nav__group-badge--dot.t-sidebar-nav__item-badge--warning {
  min-width: 6px;
  height: 6px;
  padding: 0;
}
/* A badge that asks for attention: a filled pill, its ink chosen per fill so
   it reads in both modes (see the badge tokens). */
.t-sidebar-nav__item-badge--danger,
.t-sidebar-nav__item-badge--warning {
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
  font-variant-numeric: tabular-nums;
}
.t-sidebar-nav__item-badge--danger {
  background: var(--tnzi-ai-badge-danger);
  color: var(--tnzi-ai-on-badge-danger);
}
.t-sidebar-nav__item-badge--warning {
  background: var(--tnzi-ai-badge-warning);
  color: var(--tnzi-ai-on-badge-warning);
}

/* ── Rows with a trailing action ─────────────────────────────────────────
   The row button keeps the plain row's look; the box around it owns the
   hover, so the fill stays while the pointer is on the action. */
.t-sidebar-nav__row {
  position: relative;
  display: flex;
}
.t-sidebar-nav__row:hover > .t-sidebar-nav__item:not(.is-active) {
  background: var(--tnzi-ai-sidebar-hover);
}
/* The action overhangs the row's 9px padding by 5px, as the conversation
   rows' "..." does, so the space kept for it is 5px less than its size. */
.t-sidebar-nav__item-end {
  flex-shrink: 0;
  display: flex;
  justify-content: flex-end;
  min-width: calc(var(--tnzi-ai-row-action-size, 24px) - 5px);
}
.t-sidebar-nav__item-action {
  position: absolute;
  top: 50%;
  right: 4px;
  transform: translateY(-50%);
  width: var(--tnzi-ai-row-action-size, 24px);
  height: var(--tnzi-ai-row-action-size, 24px);
  border: none;
  background: none;
  border-radius: var(--tnzi-ai-control-radius-tiny);
  color: var(--tnzi-ai-text-tertiary);
  font-size: var(--tnzi-ai-font-size-lg);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  /* Hidden until the row is hovered or holds keyboard focus, so the nav is
     not a column of buttons; on a touch screen there is no hover, so it
     always shows. */
  opacity: 0;
  transition: opacity var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease),
    background var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease),
    color var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav__row:hover .t-sidebar-nav__item-action,
.t-sidebar-nav__row:focus-within .t-sidebar-nav__item-action {
  opacity: 1;
}
.t-sidebar-nav__row:hover .t-sidebar-nav__item-badge,
.t-sidebar-nav__row:focus-within .t-sidebar-nav__item-badge {
  visibility: hidden;
}
@media (hover: none) {
  .t-sidebar-nav__item-action {
    opacity: 1;
  }
  .t-sidebar-nav__row .t-sidebar-nav__item-badge {
    visibility: hidden;
  }
}
.t-sidebar-nav__item-action:hover {
  /* Over the row's own hover fill, so the two add up to a deeper wash. */
  background: var(--tnzi-ai-sidebar-hover);
  color: var(--tnzi-ai-text);
}
</style>
