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
 * is given; `applyNavMove` makes the move on a page's groups. A drag feels
 * like a native sortable list: the row lifts and follows the pointer, the
 * other rows slide out of the way to open a gap where it will land (a folded
 * group's heading lights up instead), on release it settles into the gap and
 * then `reorder` is emitted; Escape lets everything slide back. Near the top
 * or bottom of a scrolling sidebar the sidebar scrolls. Under
 * `prefers-reduced-motion` the rows make way without animation. After a move
 * a screen reader hears where the entry is now ("Moved to position 3").
 *
 * The entry's menu lists the groups it can go to in its "Move to" submenu
 * (`TMenuSubmenu`: beside the menu on hover, Right / Enter from the keyboard;
 * `menuLabel` names each, and a `hideWhenEmpty` group that is not drawn is
 * listed too). A `hiddenEntries` group is never drawn, in the nav or a rail:
 * the other groups' entries offer Hide, and while it has entries every menu
 * of the nav (an entry's, a group row's, the nav's own) ends with a "Hidden"
 * submenu listing them, each checked; unchecking one shows it again at the
 * end of `showTo`. A `sortable` group's row drags the whole group among the
 * other sortable groups, the same way (Alt+Up / Alt+Down, its menu's Move up /
 * Move down), and emits `group-reorder`. An `editable` group's row menu offers
 * Edit group... and Delete group; with `canCreateGroup` a right click on the
 * nav or a group's row offers New group.... The nav only reports these; the
 * page changes its groups. The menu opens on a right click, the menu key or
 * Shift+F10 on a focused row, and a long press on a touch screen.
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
  canApplyNavGroupMove,
  canApplyNavMove,
  isNavItemDraggable,
  isNavItemMovable,
  navDragShifts,
  navDragTarget,
  navGroupDragIndex,
  navGroupDragShifts,
  navGroupMoveChoices,
  navMoveChoices,
  type NavDragBlock,
  type NavDragLayout,
  type NavDragTarget,
  type NavGroupDragBlock,
  type NavGroupMove,
  type NavMove,
} from '../../headless/nav-reorder'
import TContextMenu from '../overlay/TContextMenu.vue'
import TMenuItem from '../overlay/TMenuItem.vue'
import TMenuSubmenu from '../overlay/TMenuSubmenu.vue'
import TMenuSeparator from '../overlay/TMenuSeparator.vue'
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
  /** The group's name in an entry's "Move to" list ("Top" for an untitled run); by default its `label`. */
  readonly menuLabel?: string
  /** Not drawn while it has no entries; an entry's "Move to" still lists it. */
  readonly hideWhenEmpty?: boolean
  /**
   * Holds the entries the person hid (with `reorderable`). It is not drawn:
   * the other groups' entries offer Hide, which moves them to its end, and the
   * nav's menus list its entries under "Hidden", where unchecking one moves it
   * to the end of `showTo`. Nothing is dragged into it.
   */
  readonly hiddenEntries?: boolean
  /** Of a `hiddenEntries` group: the group Show puts an entry back into. */
  readonly showTo?: string
  /**
   * The group itself can be moved among the other `sortable` groups: drag its
   * row (an `inline` group's), Alt+Up / Alt+Down on it, or Move up / Move down
   * in its menu. Emits `group-reorder`; groups that are not sortable keep their
   * places, so a run of sortable groups never passes one.
   */
  readonly sortable?: boolean
  /** The person made it: its row's menu offers Edit group... (`group-edit`) and Delete group (`group-delete`). */
  readonly editable?: boolean
}

const props = withDefaults(
  defineProps<{
    groups?: ReadonlyArray<NavGroup>
    /** localStorage key the collapsed groups are remembered under (by group id); unset or `null` keeps them in memory. */
    storageKey?: string | null
    /** A right click on the nav (or on a group's row) offers New group... (`group-create`). */
    canCreateGroup?: boolean
  }>(),
  {
    groups: () => [],
    storageKey: null,
    canCreateGroup: false,
  },
)

const emit = defineEmits<{
  select: [item: NavItem, group: NavGroup]
  'group-action': [groupId: string, actionId: string]
  'item-action': [itemId: string, actionId: string]
  'group-toggle': [groupId: string, collapsed: boolean]
  /** An entry was dragged or moved to a new place (also Hide and Show); apply it and pass the new groups back. */
  reorder: [move: NavMove]
  /** A `sortable` group was dragged or moved among the sortable groups; apply it (`applyNavGroupMove`) and pass the new groups back. */
  'group-reorder': [move: NavGroupMove]
  /** New group... was chosen: the page asks for the name and adds the group. */
  'group-create': []
  /** Edit group... was chosen on an `editable` group. */
  'group-edit': [groupId: string]
  /** Delete group was chosen on an `editable` group: the page removes it (and decides where its entries go). */
  'group-delete': [groupId: string]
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

/* The groups drawn: an empty `hideWhenEmpty` group is not, and the hidden entries never are. */
const shownGroups = computed(() =>
  props.groups.filter((g) => !g.hiddenEntries && !(g.hideWhenEmpty && g.items.length === 0)),
)

function toggleGroup(group: NavGroup): void {
  if (swallowClick) {
    swallowClick = false
    return
  }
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
const announcement = ref('')

type MenuTarget = { kind: 'item'; id: string } | { kind: 'group'; id: string } | { kind: 'nav' }
const menuTarget = ref<MenuTarget | null>(null)

const hasReorderable = computed(() => props.groups.some((g) => g.reorderable))
const movable = (item: NavItem) => hasReorderable.value && isNavItemMovable(props.groups, item.id)
const draggable = (item: NavItem) => hasReorderable.value && isNavItemDraggable(props.groups, item.id)
const sortableShown = computed(() => shownGroups.value.filter((g) => g.sortable))
/* The hidden entries, each with the move that shows it again: the menus' "Hidden" submenu. */
const hiddenEntries = computed(() => {
  const group = props.groups.find((g) => g.hiddenEntries && g.reorderable)
  return (group?.items ?? []).flatMap((item) => {
    const show = navMoveChoices(props.groups, item.id).show
    return show ? [{ item, show }] : []
  })
})
const hasHidden = computed(() => hiddenEntries.value.length > 0)
const hasGroupMenu = (group: NavGroup) =>
  props.canCreateGroup || hasHidden.value || Boolean(group.editable) || Boolean(group.sortable && groupChoicesOf(group.id).up) || Boolean(group.sortable && groupChoicesOf(group.id).down)
const hasMenu = computed(() => hasReorderable.value || props.canCreateGroup || props.groups.some((g) => g.sortable || g.editable))

function groupChoicesOf(groupId: string) {
  return navGroupMoveChoices(props.groups, groupId)
}

const menuItem = computed(() => {
  const target = menuTarget.value
  if (target?.kind !== 'item') return null
  for (const group of props.groups) {
    const item = group.items.find((i) => i.id === target.id)
    if (item) return item
  }
  return null
})
const menuGroup = computed(() => {
  const target = menuTarget.value
  return target?.kind === 'group' ? props.groups.find((g) => g.id === target.id) ?? null : null
})
const itemChoices = computed(() => (menuItem.value ? navMoveChoices(props.groups, menuItem.value.id) : null))
const groupChoices = computed(() => (menuGroup.value?.sortable ? groupChoicesOf(menuGroup.value.id) : null))
const menuTitle = computed(() => menuItem.value?.label ?? menuGroup.value?.label ?? '')
/* Whether the open menu has entries of its own above "Hidden" (a separator goes between). */
const menuHasOwnItems = computed(() => {
  const target = menuTarget.value
  if (target?.kind === 'item') return Boolean(itemChoices.value)
  if (target?.kind === 'group') {
    const choices = groupChoices.value
    return props.canCreateGroup || Boolean(menuGroup.value?.editable) || Boolean(choices && (choices.up || choices.down))
  }
  return props.canCreateGroup
})

function groupName(group: NavGroup): string {
  return group.menuLabel ?? group.label ?? ''
}

/* "Move to": every group that takes entries, the one the entry is in shown as
   the current choice. A `hideWhenEmpty` group is listed though it is not drawn. */
const moveDestinations = computed(() => {
  const item = menuItem.value
  const choices = itemChoices.value
  if (!item || !choices) return []
  return props.groups
    .filter((g) => g.reorderable && !g.hiddenEntries)
    .map((g) => {
      const current = g.items.some((i) => i.id === item.id)
      return { id: g.id, label: groupName(g), current, move: choices.toGroups.find((m) => m.toGroupId === g.id) ?? null }
    })
    .filter((d) => d.current || d.move)
})

/* The words a screen reader hears after a move, from the move itself (the
   page has not passed the new groups back yet). */
function announce(move: NavMove): void {
  const position = move.index + 1
  const to = props.groups.find((g) => g.id === move.toGroupId)
  const name = to ? groupName(to) : ''
  announcement.value =
    move.fromGroupId === move.toGroupId || !name
      ? formatAiMessage(t.value.sidebar.movedTo, { position })
      : formatAiMessage(t.value.sidebar.movedToGroup, { group: name, position })
}

/* Focus follows a keyboard move: the row is re-rendered in its new place.
   The first of these blocks that is drawn takes it. */
let refocus: string[] = []
/* Hidden, the row is gone: focus goes to the entry that took its place (else
   the one before it), else to its group's row. */
function hiddenRefocus(move: NavMove): string[] {
  const from = props.groups.find((g) => g.id === move.fromGroupId)
  if (!from) return []
  const index = from.items.findIndex((i) => i.id === move.itemId)
  const rest = from.items.filter((i) => i.id !== move.itemId)
  const near = [rest[index], rest[index - 1]].filter((i): i is NavItem => i !== undefined)
  return [...near.map((i) => `item:${i.id}`), `head:${from.id}`]
}
function commit(move: NavMove, keepFocus: boolean): void {
  if (!canApplyNavMove(props.groups, move)) return
  const to = props.groups.find((g) => g.id === move.toGroupId)
  /* Into a folded group (Move to More) the row is not drawn: focus goes to the group's row. */
  const folded = to && canCollapse(to) && isCollapsed(to)
  refocus = !keepFocus
    ? []
    : to?.hiddenEntries
      ? hiddenRefocus(move)
      : [folded ? `head:${move.toGroupId}` : `item:${move.itemId}`]
  announce(move)
  emit('reorder', move)
}
function commitGroup(move: NavGroupMove, keepFocus: boolean): void {
  if (!canApplyNavGroupMove(props.groups, move)) return
  refocus = keepFocus ? [`head:${move.groupId}`] : []
  announcement.value = formatAiMessage(t.value.sidebar.movedTo, { position: move.index + 1 })
  emit('group-reorder', move)
}
watch(
  () => props.groups,
  () => {
    if (refocus.length === 0) return
    const keys = refocus
    refocus = []
    void nextTick(() => {
      for (const key of keys) {
        const el = navEl.value?.querySelector<HTMLElement>(`[data-nav-block="${CSS.escape(key)}"]`)
        const target = el?.matches('button') ? el : el?.querySelector<HTMLElement>('.t-sidebar-nav__item')
        if (!target) continue
        target.focus()
        return
      }
    })
  },
  { flush: 'post' },
)

function openMenuAt(target: MenuTarget, at: MouseEvent | { x: number; y: number }): void {
  menuTarget.value = target
  menu.value?.openAt(at)
}
function onContextMenu(item: NavItem, event: MouseEvent): void {
  if (!movable(item)) return
  openMenuAt({ kind: 'item', id: item.id }, event)
}
function onGroupContextMenu(group: NavGroup, event: MouseEvent): void {
  if (!hasGroupMenu(group)) return
  openMenuAt({ kind: 'group', id: group.id }, event)
}
/* Anywhere else on the nav (between rows, on a fixed entry): New group..., Hidden. */
function onNavContextMenu(event: MouseEvent): void {
  if (event.defaultPrevented || !(props.canCreateGroup || hasHidden.value)) return
  openMenuAt({ kind: 'nav' }, event)
}
function choose(move: NavMove | null, close: () => void): void {
  close()
  if (move) commit(move, true)
}
function chooseGroupMove(move: NavGroupMove | null, close: () => void): void {
  close()
  if (move) commitGroup(move, true)
}
function chooseGroup(action: 'group-edit' | 'group-delete', close: () => void): void {
  const id = menuGroup.value?.id
  close()
  if (!id) return
  if (action === 'group-edit') emit('group-edit', id)
  else emit('group-delete', id)
}
function chooseCreate(close: () => void): void {
  close()
  emit('group-create')
}

function onRowKeydown(item: NavItem, event: KeyboardEvent): void {
  if (!event.altKey || (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') || !draggable(item)) return
  const choices = navMoveChoices(props.groups, item.id)
  const move = event.key === 'ArrowUp' ? choices.up : choices.down
  event.preventDefault()
  if (move) commit(move, true)
}
function onGroupKeydown(group: NavGroup, event: KeyboardEvent): void {
  if (!event.altKey || (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') || !group.sortable) return
  const choices = groupChoicesOf(group.id)
  const move = event.key === 'ArrowUp' ? choices.up : choices.down
  event.preventDefault()
  if (move) commitGroup(move, true)
}

/* Pointer: a mouse or pen drags once it has moved a few pixels; a finger
   held still opens the menu instead (a drag would fight the scroll).

   A drag works like a native sortable list. The row lifts (a slight scale and
   a shadow) and follows the pointer up and down; the other rows slide out of
   the way to open a gap where it will land (`navDragTarget` /
   `navDragShifts`, read against the layout measured when the drag starts);
   on release it settles into the gap and only then is `reorder` emitted, so
   the new order replaces the moved rows without a jump. Escape lets
   everything slide back. Near the top or bottom edge of a scrolling sidebar
   the sidebar scrolls. Under `prefers-reduced-motion` the rows still make
   way, without animation, and nothing scales.

   A `sortable` group's row drags its whole group (the row and its open
   entries) the same way among the other sortable groups (`navGroupDragIndex`
   / `navGroupDragShifts`), then `group-reorder` is emitted. */
const DRAG_THRESHOLD = 4
const LONG_PRESS_MS = 500
/** How long the slide of the rows and the settle of the dropped row take (ms). */
const SETTLE_MS = 180 // = --t-sidebar-nav-settle
/** How close (px) to a scrolling sidebar's edge the pointer starts scrolling it, and the fastest step per frame. */
const AUTO_SCROLL_EDGE = 40
const AUTO_SCROLL_MAX = 14

interface Press {
  readonly kind: 'item' | 'group'
  readonly id: string
  readonly groupId: string
  readonly x: number
  readonly y: number
  readonly pointerId: number
  /** Whether a mouse or pen may drag it (else only the menu: a long press, a right click). */
  readonly drags: boolean
}
let press: Press | null = null
let longPress: ReturnType<typeof setTimeout> | null = null
let swallowClick = false

interface DragState {
  readonly itemId: string
  readonly layout: NavDragLayout
  /** The key of each block of `layout.blocks`, in the same order. */
  readonly keys: readonly string[]
  /** The pointer's y within the nav when the drag started. */
  readonly startY: number
  readonly height: number
  target: NavDragTarget
  /** The dragged row's offset from its place (px). */
  dy: number
  /** Released: the row is settling into its place, everything else holds still. */
  settling: boolean
}

interface GroupDragState {
  readonly groupId: string
  /** The drawn sortable groups when the drag started, top to bottom. */
  readonly blocks: readonly NavGroupDragBlock[]
  readonly startY: number
  /** Where the dragged group would go among `blocks`, once it has left its place. */
  index: number
  dy: number
  settling: boolean
}

const drag = ref<DragState | null>(null)
const groupDrag = ref<GroupDragState | null>(null)
/* One frame with no transitions, while the rows' offsets are dropped and the
   new order (or the old one, after Escape) takes their place. */
const instant = ref(false)
const reducedMotion = (): boolean =>
  typeof window !== 'undefined' && typeof window.matchMedia === 'function' && window.matchMedia('(prefers-reduced-motion: reduce)').matches

const draggingId = computed(() => drag.value?.itemId ?? null)
const draggingGroupId = computed(() => groupDrag.value?.groupId ?? null)
const settling = computed(() => Boolean(drag.value?.settling || groupDrag.value?.settling))
const dropHeading = computed(() => (drag.value?.target.intoHeading ? drag.value.target.groupId : null))
const shiftByKey = computed(() => {
  const state = drag.value
  const map = new Map<string, number>()
  if (!state) return map
  const { shifts, landing } = navDragShifts(state.layout, state.itemId, state.target)
  state.keys.forEach((key, i) => {
    if (shifts[i]) map.set(key, shifts[i]!)
  })
  map.set(`item:${state.itemId}`, state.settling ? landing : state.dy)
  return map
})
const groupShifts = computed(() => {
  const state = groupDrag.value
  const map = new Map<string, number>()
  if (!state) return map
  const index = state.blocks.findIndex((b) => b.groupId === state.groupId)
  const { shifts, landing } = navGroupDragShifts(state.blocks, state.groupId, state.index < 0 ? index : state.index)
  state.blocks.forEach((block, i) => {
    if (shifts[i]) map.set(block.groupId, shifts[i]!)
  })
  map.set(state.groupId, state.settling ? landing : state.dy)
  return map
})

/** The inline style of a heading or row while a drag goes on: its slide, or the dragged row's lift. */
function blockStyle(key: string): Record<string, string> | undefined {
  const state = drag.value
  if (!state) return undefined
  const offset = shiftByKey.value.get(key) ?? 0
  if (key !== `item:${state.itemId}`) return offset ? { transform: `translate3d(0, ${offset}px, 0)` } : undefined
  /* Over a folded group's heading it shrinks a little and lets the lit heading
     show through: it is going into the group, not into a gap. */
  const into = state.target.intoHeading
  const scale = state.settling || reducedMotion() ? '' : into ? ' scale(0.96)' : ' scale(1.02)'
  const opacity = into ? (state.settling ? '0' : '0.85') : undefined
  return {
    transform: `translate3d(0, ${offset}px, 0)${scale}`,
    ...(opacity ? { opacity } : {}),
  }
}

/** The inline style of a sortable group while a group drag goes on. */
function groupStyle(groupId: string): Record<string, string> | undefined {
  const state = groupDrag.value
  if (!state) return undefined
  const offset = groupShifts.value.get(groupId) ?? 0
  if (groupId !== state.groupId) return offset ? { transform: `translate3d(0, ${offset}px, 0)` } : undefined
  const scale = state.settling || reducedMotion() ? '' : ' scale(1.02)'
  return { transform: `translate3d(0, ${offset}px, 0)${scale}` }
}

/* The layout when the drag starts: every visible heading and row, top to
   bottom, measured from the nav's top. A folded group's rows are hidden and
   left out; dropping on its heading puts the entry at its end. */
function measure(itemId: string): { layout: NavDragLayout; keys: string[]; height: number } | null {
  const root = navEl.value
  if (!root) return null
  const base = root.getBoundingClientRect().top
  const blocks: NavDragBlock[] = []
  const keys: string[] = []
  let height = 0
  for (const el of Array.from(root.querySelectorAll<HTMLElement>('[data-nav-block]'))) {
    const key = el.dataset.navBlock!
    const groupId = el.closest<HTMLElement>('[data-nav-group]')?.dataset.navGroup
    const group = props.groups.find((g) => g.id === groupId)
    if (!group) continue
    const isRow = key.startsWith('item:')
    if (isRow && canCollapse(group) && isCollapsed(group)) continue
    const box = el.getBoundingClientRect()
    const id = isRow ? key.slice(5) : undefined
    if (id === itemId) height = box.bottom - box.top
    blocks.push({ kind: isRow ? 'row' : 'heading', groupId: group.id, itemId: id, top: box.top - base, bottom: box.bottom - base })
    keys.push(key)
  }
  const collapsedGroups = props.groups.filter((g) => canCollapse(g) && isCollapsed(g)).map((g) => g.id)
  /* The rows' gap is the nav's own (1px); a shell that changes it is read off two rows in a run. */
  let gap = 1
  for (let i = 0; i + 1 < blocks.length; i += 1) {
    const one = blocks[i]!
    const two = blocks[i + 1]!
    if (one.kind === 'row' && two.kind === 'row' && one.groupId === two.groupId) {
      gap = Math.max(0, two.top - one.bottom)
      break
    }
  }
  return { layout: { blocks, collapsedGroups, gap }, keys, height }
}

/* The drawn sortable groups, each its whole box (row and open entries), from the nav's top. */
function measureGroups(): NavGroupDragBlock[] {
  const root = navEl.value
  if (!root) return []
  const base = root.getBoundingClientRect().top
  return sortableShown.value.flatMap((group) => {
    const el = root.querySelector<HTMLElement>(`[data-nav-group="${CSS.escape(group.id)}"]`)
    if (!el) return []
    const box = el.getBoundingClientRect()
    return [{ groupId: group.id, top: box.top - base, bottom: box.bottom - base }]
  })
}

function startPress(next: Press, event: PointerEvent, onLongPress: () => void): void {
  press = next
  if (event.pointerType === 'touch') {
    longPress = setTimeout(() => {
      longPress = null
      swallowClick = true
      onLongPress()
      press = null
    }, LONG_PRESS_MS)
  }
  window.addEventListener('pointermove', onPointerMove)
  window.addEventListener('pointerup', onPointerUp)
  window.addEventListener('pointercancel', onPointerCancel)
}

function onRowPointerDown(item: NavItem, group: NavGroup, event: PointerEvent): void {
  if (event.button !== 0 || !movable(item) || drag.value || groupDrag.value) return
  const point = { x: event.clientX, y: event.clientY }
  startPress(
    { kind: 'item', id: item.id, groupId: group.id, x: point.x, y: point.y, pointerId: event.pointerId, drags: draggable(item) },
    event,
    () => openMenuAt({ kind: 'item', id: item.id }, point),
  )
}

function onGroupPointerDown(group: NavGroup, event: PointerEvent): void {
  if (event.button !== 0 || drag.value || groupDrag.value) return
  const drags = Boolean(group.sortable) && sortableShown.value.length > 1
  if (!drags && !hasGroupMenu(group)) return
  const point = { x: event.clientX, y: event.clientY }
  startPress(
    { kind: 'group', id: group.id, groupId: group.id, x: point.x, y: point.y, pointerId: event.pointerId, drags },
    event,
    () => {
      if (hasGroupMenu(group)) openMenuAt({ kind: 'group', id: group.id }, point)
    },
  )
}

let lastClientY = 0

function onPointerMove(event: PointerEvent): void {
  if (!press || event.pointerId !== press.pointerId) return
  const moved = Math.hypot(event.clientX - press.x, event.clientY - press.y)
  if (event.pointerType === 'touch') {
    if (moved > 8) endPress()
    return
  }
  if (!drag.value && !groupDrag.value) {
    if (moved < DRAG_THRESHOLD || !press.drags) return
    if (!(press.kind === 'item' ? startDrag() : startGroupDrag())) return
  }
  event.preventDefault()
  lastClientY = event.clientY
  follow()
}

function startDrag(): boolean {
  if (!press || !navEl.value) return false
  const measured = measure(press.id)
  const homeGroup = props.groups.find((g) => g.id === press!.groupId)
  if (!measured || !homeGroup || measured.height === 0) return false
  const target: NavDragTarget = {
    groupId: homeGroup.id,
    index: homeGroup.items.findIndex((i) => i.id === press!.id),
    intoHeading: false,
    home: true,
  }
  drag.value = {
    itemId: press.id,
    layout: measured.layout,
    keys: measured.keys,
    startY: press.y - navEl.value.getBoundingClientRect().top,
    height: measured.height,
    target,
    dy: 0,
    settling: false,
  }
  beginDragging()
  return true
}

function startGroupDrag(): boolean {
  if (!press || !navEl.value) return false
  const blocks = measureGroups()
  const index = blocks.findIndex((b) => b.groupId === press!.id)
  if (index < 0 || blocks[index]!.bottom === blocks[index]!.top) return false
  groupDrag.value = {
    groupId: press.id,
    blocks,
    startY: press.y - navEl.value.getBoundingClientRect().top,
    index,
    dy: 0,
    settling: false,
  }
  beginDragging()
  return true
}

function beginDragging(): void {
  window.addEventListener('keydown', onDragKeydown, true)
  document.body.style.cursor = 'grabbing'
  scroller = navEl.value ? scrollParent(navEl.value) : null
  scroller?.addEventListener('scroll', follow, { passive: true })
  autoScrollFrame = requestAnimationFrame(autoScroll)
}

/* The dragged row (or group) under the pointer, kept within the nav, and the place it would drop. */
function follow(): void {
  const root = navEl.value
  if (!root) return
  const box = root.getBoundingClientRect()
  const y = lastClientY - box.top
  const state = drag.value
  if (state && !state.settling) {
    const origin = state.layout.blocks.find((b) => b.itemId === state.itemId)
    const top = origin ? origin.top : 0
    const max = box.bottom - box.top - state.height - top
    state.dy = Math.max(Math.min(y - state.startY, max), Math.min(-top, max))
    state.target = navDragTarget(props.groups, state.layout, state.itemId, y) ?? state.target
    return
  }
  const group = groupDrag.value
  if (group && !group.settling) {
    /* Kept between the first and the last sortable group: it never passes a group that stays put. */
    const own = group.blocks.find((b) => b.groupId === group.groupId)!
    const first = group.blocks[0]!
    const last = group.blocks[group.blocks.length - 1]!
    group.dy = Math.max(first.top - own.top, Math.min(y - group.startY, last.bottom - own.bottom))
    group.index = navGroupDragIndex(group.blocks, group.groupId, y)
  }
}

/* ── Auto-scroll near the edges of a scrolling sidebar ── */
let scroller: HTMLElement | null = null
let autoScrollFrame = 0

function scrollParent(el: HTMLElement): HTMLElement | null {
  for (let node = el.parentElement; node; node = node.parentElement) {
    const overflow = getComputedStyle(node).overflowY
    if ((overflow === 'auto' || overflow === 'scroll') && node.scrollHeight > node.clientHeight) return node
  }
  return null
}

function autoScroll(): void {
  autoScrollFrame = 0
  if ((!drag.value && !groupDrag.value) || settling.value) return
  if (scroller) {
    const box = scroller.getBoundingClientRect()
    const fromTop = lastClientY - box.top
    const fromBottom = box.bottom - lastClientY
    let step = 0
    if (fromTop < AUTO_SCROLL_EDGE) step = -Math.ceil(AUTO_SCROLL_MAX * (1 - Math.max(fromTop, 0) / AUTO_SCROLL_EDGE))
    else if (fromBottom < AUTO_SCROLL_EDGE) step = Math.ceil(AUTO_SCROLL_MAX * (1 - Math.max(fromBottom, 0) / AUTO_SCROLL_EDGE))
    if (step) {
      const before = scroller.scrollTop
      scroller.scrollTop = before + step
      if (scroller.scrollTop !== before) follow()
    }
  }
  autoScrollFrame = requestAnimationFrame(autoScroll)
}

function onPointerUp(event: PointerEvent): void {
  if (press && event.pointerId !== press.pointerId) return
  if (!drag.value && !groupDrag.value) {
    endPress()
    return
  }
  swallowNextClick()
  release(true)
}

function onPointerCancel(): void {
  if (drag.value || groupDrag.value) release(false)
  else endPress()
}

function onDragKeydown(event: KeyboardEvent): void {
  if (event.key !== 'Escape') return
  /* The drag claims the Escape, so a dialog or drawer under the sidebar does not close too. */
  event.preventDefault()
  event.stopPropagation()
  swallowNextClick()
  release(false)
}

/* The click that ends a drag arrives right after the pointer is released; a
   later one is a visit again, even when that click went to no row. */
function swallowNextClick(): void {
  swallowClick = true
  setTimeout(() => {
    swallowClick = false
  }, 0)
}

let settleTimer: ReturnType<typeof setTimeout> | null = null

/* Released (`drop`) or cancelled: the row (or group) settles where it lands
   (or slides back with everything else), then the move is reported. */
function release(drop: boolean): void {
  endPress()
  const state = drag.value
  const group = groupDrag.value
  let report: (() => void) | null = null
  if (state && !state.settling) {
    if (!drop) state.target = { groupId: homeGroupOf(state.itemId), index: 0, intoHeading: false, home: true }
    const target = state.target
    const move: NavMove | null = drop && !target.home
      ? { itemId: state.itemId, fromGroupId: homeGroupOf(state.itemId), toGroupId: target.groupId, index: target.index }
      : null
    state.settling = true
    if (move) report = () => commit(move, false)
  } else if (group && !group.settling) {
    const from = group.blocks.findIndex((b) => b.groupId === group.groupId)
    if (!drop) group.index = from
    const move = drop && group.index !== from ? groupMoveFor(group) : null
    group.settling = true
    if (move) report = () => commitGroup(move, false)
  } else {
    return
  }
  const finish = () => {
    settleTimer = null
    instant.value = true
    drag.value = null
    groupDrag.value = null
    report?.()
    void nextTick(() => requestAnimationFrame(() => {
      instant.value = false
    }))
  }
  if (reducedMotion()) finish()
  else settleTimer = setTimeout(finish, SETTLE_MS)
}

/* The drop's place among the drawn sortable groups, as a place among all of
   them (an empty `hideWhenEmpty` one is not drawn but keeps its place). */
function groupMoveFor(state: GroupDragState): NavGroupMove {
  const all = props.groups.filter((g) => g.sortable && g.id !== state.groupId).map((g) => g.id)
  const drawn = state.blocks.filter((b) => b.groupId !== state.groupId).map((b) => b.groupId)
  const before = drawn[state.index]
  const index = before !== undefined ? all.indexOf(before) : drawn.length ? all.indexOf(drawn[drawn.length - 1]!) + 1 : all.length
  return { groupId: state.groupId, index }
}

function homeGroupOf(itemId: string): string {
  return props.groups.find((g) => g.items.some((i) => i.id === itemId))?.id ?? ''
}

/* The press ends: listeners off. A drag in progress is left to `release`. */
function endPress(): void {
  if (longPress) clearTimeout(longPress)
  longPress = null
  press = null
  window.removeEventListener('pointermove', onPointerMove)
  window.removeEventListener('pointerup', onPointerUp)
  window.removeEventListener('pointercancel', onPointerCancel)
  window.removeEventListener('keydown', onDragKeydown, true)
  if (autoScrollFrame) cancelAnimationFrame(autoScrollFrame)
  autoScrollFrame = 0
  scroller?.removeEventListener('scroll', follow)
  scroller = null
  if (drag.value || groupDrag.value) document.body.style.cursor = ''
}

onBeforeUnmount(() => {
  endPress()
  if (settleTimer) clearTimeout(settleTimer)
  drag.value = null
  groupDrag.value = null
})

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
  <nav
    ref="navEl"
    class="t-sidebar-nav"
    :class="{ 'is-dragging': draggingId || draggingGroupId, 'is-settling': settling, 'is-instant': instant }"
    @contextmenu="onNavContextMenu"
  >
    <div
      v-for="group in shownGroups"
      :key="group.id"
      class="t-sidebar-nav__group"
      :class="{
        'is-drop-target': dropHeading === group.id,
        'is-dragged-group': draggingGroupId === group.id,
        't-sidebar-nav__group--inline': group.inline && group.label,
      }"
      :data-nav-group="group.id"
      :data-nav-sortable="group.sortable ? '' : undefined"
      :style="group.sortable ? groupStyle(group.id) : undefined"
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
        :data-nav-block="`head:${group.id}`"
        :style="blockStyle(`head:${group.id}`)"
        @click="toggleGroup(group)"
        @keydown="onGroupKeydown(group, $event)"
        @pointerdown="onGroupPointerDown(group, $event)"
        @contextmenu="onGroupContextMenu(group, $event)"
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
      <div
        v-else-if="group.label"
        class="t-sidebar-nav__head t-sidebar-heading"
        :data-nav-block="`head:${group.id}`"
        :style="blockStyle(`head:${group.id}`)"
      >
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
              :data-nav-block="`item:${item.id}`"
              :style="blockStyle(`item:${item.id}`)"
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
              :data-nav-block="`item:${item.id}`"
              :style="blockStyle(`item:${item.id}`)"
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
    <span class="sr-only" aria-live="polite" data-nav-announce>{{ announcement }}</span>
    <TContextMenu v-if="hasMenu" ref="menu" :label="menuTitle" width="sm">
      <template #default="{ close }">
        <!-- An entry: up, down, Move to, Hide. -->
        <template v-if="menuTarget?.kind === 'item' && itemChoices">
          <TMenuItem icon="lucide:arrow-up" :disabled="!itemChoices.up" data-nav-move="up" @click="choose(itemChoices.up, close)">
            {{ t.sidebar.moveUp }}
          </TMenuItem>
          <TMenuItem icon="lucide:arrow-down" :disabled="!itemChoices.down" data-nav-move="down" @click="choose(itemChoices.down, close)">
            {{ t.sidebar.moveDown }}
          </TMenuItem>
          <TMenuSubmenu v-if="itemChoices.toGroups.length" id="nav-move-to" data-nav-move-to icon="lucide:folder-input" :label="t.sidebar.moveTo">
            <TMenuItem
              v-for="dest in moveDestinations"
              :key="dest.id"
              :checked="dest.current"
              :disabled="dest.current"
              :data-nav-move="dest.id"
              @click="choose(dest.move, close)"
            >
              {{ dest.label }}
            </TMenuItem>
          </TMenuSubmenu>
          <template v-if="itemChoices.hide">
            <TMenuSeparator />
            <TMenuItem icon="lucide:eye-off" data-nav-hide @click="choose(itemChoices.hide, close)">
              {{ t.sidebar.hideEntry }}
            </TMenuItem>
          </template>
        </template>
        <!-- A group's row: up, down, edit, delete (the person's own), New group. -->
        <template v-else-if="menuTarget?.kind === 'group' && menuGroup">
          <template v-if="groupChoices && (groupChoices.up || groupChoices.down)">
            <TMenuItem icon="lucide:arrow-up" :disabled="!groupChoices.up" data-nav-group-move="up" @click="chooseGroupMove(groupChoices.up, close)">
              {{ t.sidebar.moveUp }}
            </TMenuItem>
            <TMenuItem icon="lucide:arrow-down" :disabled="!groupChoices.down" data-nav-group-move="down" @click="chooseGroupMove(groupChoices.down, close)">
              {{ t.sidebar.moveDown }}
            </TMenuItem>
          </template>
          <template v-if="menuGroup.editable">
            <TMenuSeparator v-if="groupChoices && (groupChoices.up || groupChoices.down)" />
            <TMenuItem icon="lucide:pencil" data-nav-group-edit @click="chooseGroup('group-edit', close)">
              {{ t.sidebar.editGroup }}
            </TMenuItem>
            <TMenuItem icon="lucide:trash-2" danger data-nav-group-delete @click="chooseGroup('group-delete', close)">
              {{ t.sidebar.deleteGroup }}
            </TMenuItem>
          </template>
          <template v-if="canCreateGroup">
            <TMenuSeparator v-if="menuGroup.editable || (groupChoices && (groupChoices.up || groupChoices.down))" />
            <TMenuItem icon="lucide:folder-plus" data-nav-group-create @click="chooseCreate(close)">
              {{ t.sidebar.newGroup }}
            </TMenuItem>
          </template>
        </template>
        <TMenuItem v-else-if="menuTarget?.kind === 'nav' && canCreateGroup" icon="lucide:folder-plus" data-nav-group-create @click="chooseCreate(close)">
          {{ t.sidebar.newGroup }}
        </TMenuItem>
        <!-- Every menu of the nav ends with the hidden entries, while there are any. -->
        <template v-if="hasHidden">
          <TMenuSeparator v-if="menuHasOwnItems" />
          <TMenuSubmenu id="nav-hidden" data-nav-hidden icon="lucide:eye-off" :label="t.sidebar.hiddenNav">
            <TMenuItem
              v-for="entry in hiddenEntries"
              :key="entry.item.id"
              role="menuitemcheckbox"
              aria-checked="true"
              :icon="entry.item.icon"
              checked
              :data-nav-show="entry.item.id"
              @click="choose(entry.show, close)"
            >
              {{ entry.item.label }}
            </TMenuItem>
          </TMenuSubmenu>
        </template>
      </template>
    </TContextMenu>
  </nav>
</template>

<style scoped>
.t-sidebar-nav {
  /* The slide and settle of a drag; `SETTLE_MS` in the script waits as long. */
  --t-sidebar-nav-settle: 180ms;
  position: relative;
  display: flex;
  flex-direction: column;
}
/* Rearranging. While a drag goes on, the headings and rows slide (transform)
   to open the gap where the dragged entry will land; the dragged row is lifted
   above them, follows the pointer with no transition, then settles with one.
   No hover fill under a drag: the pointer is carrying something. */
.t-sidebar-nav.is-dragging {
  cursor: grabbing;
  user-select: none;
}
.t-sidebar-nav.is-dragging [data-nav-block] {
  transition: transform var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav.is-dragging .t-sidebar-nav__item:not(.is-active):not(.is-dragged):hover,
.t-sidebar-nav.is-dragging .t-sidebar-nav__row:hover > .t-sidebar-nav__item:not(.is-active) {
  background: transparent;
}
.t-sidebar-nav.is-dragging .t-sidebar-nav__item-action {
  opacity: 0;
}
/* Above the rows' own fills (hover, selected), which it would otherwise lose
   to: the pointer is always over it. */
.t-sidebar-nav.is-dragging .is-dragged {
  position: relative;
  z-index: 1;
  border-radius: var(--tnzi-ai-radius-control);
  /* An opaque row: the sidebar's canvas under the row's own hover wash. */
  background-color: var(--tnzi-ai-sidebar-bg);
  background-image: linear-gradient(var(--tnzi-ai-sidebar-hover), var(--tnzi-ai-sidebar-hover));
  box-shadow: var(--tnzi-ai-shadow-md);
  cursor: grabbing;
}
.t-sidebar-nav.is-dragging:not(.is-settling) .is-dragged {
  transition: box-shadow var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease),
    opacity var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav.is-settling .is-dragged {
  box-shadow: none;
  transition: transform var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease),
    box-shadow var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease),
    opacity var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease);
}
/* The frame the offsets are dropped and the new order is drawn: no slide. */
.t-sidebar-nav.is-instant [data-nav-block] {
  transition: none !important;
}
/* A group drag: the sortable groups slide, the dragged one is lifted over them. */
.t-sidebar-nav.is-dragging [data-nav-sortable] {
  transition: transform var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav.is-dragging .is-dragged-group {
  position: relative;
  z-index: 1;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-sidebar-bg);
  box-shadow: var(--tnzi-ai-shadow-md);
}
.t-sidebar-nav.is-dragging:not(.is-settling) .is-dragged-group {
  transition: box-shadow var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav.is-settling .is-dragged-group {
  box-shadow: none;
  transition: transform var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease),
    box-shadow var(--t-sidebar-nav-settle) var(--tnzi-ai-easing, ease);
}
.t-sidebar-nav.is-instant [data-nav-sortable] {
  transition: none !important;
}
@media (prefers-reduced-motion: reduce) {
  .t-sidebar-nav [data-nav-sortable],
  .t-sidebar-nav.is-dragging [data-nav-sortable],
  .t-sidebar-nav [data-nav-block],
  .t-sidebar-nav.is-dragging [data-nav-block],
  .t-sidebar-nav .is-dragged {
    transition: none !important;
  }
}
.t-sidebar-nav__group.is-drop-target .t-sidebar-heading,
.t-sidebar-nav__group.is-drop-target .t-sidebar-nav__toggle {
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-sidebar-hover);
  box-shadow: inset 0 0 0 1px var(--tnzi-ai-accent);
  transition: background var(--tnzi-ai-duration-fast, 120ms) var(--tnzi-ai-easing, ease);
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
.t-sidebar-nav__row:has(:focus-visible) .t-sidebar-nav__item-action {
  opacity: 1;
}
.t-sidebar-nav__row:hover .t-sidebar-nav__item-badge,
.t-sidebar-nav__row:has(:focus-visible) .t-sidebar-nav__item-badge {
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
