/**
 * Fly-out submenus of a popover menu: whether this device flies a submenu out
 * beside the menu or drills into it in place, which one is open, where it
 * sits on screen, and the pointer events that open and close it.
 *
 * With a mouse (`(hover: hover) and (pointer: fine)`, 768px wide or more) a
 * submenu flies out: resting the pointer on its item opens it, the pointer may
 * cut diagonally across other rows into it, and it closes a moment after the
 * pointer has left both (`headless/submenu-intent`). With a finger, on a
 * narrow screen, or after a tap on a hybrid laptop's touch screen, the menu
 * drills in place instead (`resolveMenuLevel` in `user-menu.ts`), which the
 * component does itself: `flies()` says which way an activation goes.
 *
 * The fly-out is an element inside the menu (so the pointer moving into it
 * never leaves the menu, and a click in it is the menu's), drawn
 * `position: fixed` beside it: its first row level with the item that opened
 * it, on the left when the right has no room, and kept inside the window.
 * `TUserMenu` and `TModelPicker` use it.
 */
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch, type Ref } from 'vue'
import { placeBeside } from '../../headless/place-beside'
import { createSubmenuIntent, type MenuPoint } from '../../headless/submenu-intent'
import { useViewportBelow } from '../../headless/useViewportBelow'
import { MENU_ITEM_SELECTOR } from './menu-keys'

/** Below this width a submenu drills in place: the shell's phone layout. */
export const FLYOUT_MIN_WIDTH = 768
/** Space between the menu and a fly-out. */
const FLYOUT_GAP = 4
/** A fly-out's padding plus its border, when it has no row to measure: its first row lines up with its item. */
const FLYOUT_ROW_OFFSET = 7
const FINE_HOVER_QUERY = '(hover: hover) and (pointer: fine)'

export interface MenuFlyoutOptions {
  /** Whether the menu itself is open; closing it closes the fly-out. */
  readonly menuOpen: Ref<boolean>
  /** The open fly-out's element. */
  readonly panel: Ref<HTMLElement | null>
  /** The row of the item `id` in the menu (not in the fly-out). */
  readonly itemElement: (id: string) => HTMLElement | null
}

export function useMenuFlyout(options: MenuFlyoutOptions) {
  const narrowViewport = useViewportBelow(FLYOUT_MIN_WIDTH)
  const fineHover = ref(false)
  let hoverQuery: MediaQueryList | null = null
  const onHoverQueryChange = (event: MediaQueryListEvent): void => {
    fineHover.value = event.matches
  }

  onMounted(() => {
    if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') return
    hoverQuery = window.matchMedia(FINE_HOVER_QUERY)
    fineHover.value = hoverQuery.matches
    hoverQuery.addEventListener?.('change', onHoverQueryChange)
  })

  /** Whether submenus fly out on this device. */
  const flyoutMode = computed(() => fineHover.value && !narrowViewport.value)
  /* A tap still drills in place even in fly-out mode: a hybrid laptop reports
     a fine hovering pointer while its user is using the touch screen. */
  let lastPointerType = ''

  /** The id of the item whose fly-out is open, or `null`. */
  const openId = ref<string | null>(null)
  /** False until the open fly-out has been placed (hide it until then). */
  const placed = ref(false)
  const intent = createSubmenuIntent({
    submenuRect: () => options.panel.value?.getBoundingClientRect() ?? null,
    onChange: (id) => (openId.value = id),
  })

  function place(): void {
    const panel = options.panel.value
    const item = openId.value === null ? null : options.itemElement(openId.value)
    const menu = item?.closest<HTMLElement>('.t-popover-menu')
    if (!panel || !item || !menu || typeof window === 'undefined') return
    panel.style.top = '0px'
    panel.style.left = '0px'
    /* Measured at the origin first, in case an ancestor is transformed. */
    const origin = panel.getBoundingClientRect()
    const menuBox = menu.getBoundingClientRect()
    const itemBox = item.getBoundingClientRect()
    /* Its first row's distance from its top: the panels differ in padding and border. */
    const firstRow = panel.querySelector<HTMLElement>(MENU_ITEM_SELECTOR)
    const rowOffset = firstRow ? firstRow.getBoundingClientRect().top - origin.top : FLYOUT_ROW_OFFSET
    const position = placeBeside(
      { top: itemBox.top - rowOffset, left: menuBox.left, width: menuBox.width, height: itemBox.height },
      { width: panel.offsetWidth, height: panel.offsetHeight },
      { width: window.innerWidth, height: window.innerHeight },
      { side: 'right', align: 'start', gap: FLYOUT_GAP, edge: 8 },
    )
    panel.style.top = `${position.top - origin.top}px`
    panel.style.left = `${position.left - origin.left}px`
    panel.dataset.side = position.side
    placed.value = true
  }

  let frame = 0
  function schedulePlace(): void {
    if (frame || typeof window === 'undefined') return
    frame = window.requestAnimationFrame(() => {
      frame = 0
      place()
    })
  }

  function listen(): void {
    if (typeof window === 'undefined') return
    window.addEventListener('resize', schedulePlace)
    window.addEventListener('scroll', schedulePlace, true)
    void nextTick(place)
  }

  function unlisten(): void {
    if (typeof window === 'undefined') return
    window.removeEventListener('resize', schedulePlace)
    window.removeEventListener('scroll', schedulePlace, true)
    if (frame) window.cancelAnimationFrame(frame)
    frame = 0
  }

  watch(options.menuOpen, (isOpen) => {
    if (!isOpen) intent.close()
  })
  watch(flyoutMode, () => intent.close())
  watch(openId, (id) => {
    placed.value = false
    if (id === null) unlisten()
    else listen()
  })

  onBeforeUnmount(() => {
    intent.destroy()
    unlisten()
    hoverQuery?.removeEventListener?.('change', onHoverQueryChange)
  })

  /* Pointer events, mouse only: a finger has no hover, and its tap is a click. */
  const hovers = (event: PointerEvent): boolean => flyoutMode.value && event.pointerType !== 'touch'
  const pointOf = (event: PointerEvent): MenuPoint => ({ x: event.clientX, y: event.clientY })

  return {
    flyoutMode,
    openId,
    placed,
    place,
    /** Whether activating an item with a submenu now flies it out (else it drills in place). */
    flies: (): boolean => flyoutMode.value && lastPointerType !== 'touch',
    /** Opens `id`'s fly-out now, pinned (a click or a key). */
    openNow: (id: string): void => intent.openNow(id),
    close: (): void => intent.close(),
    /** The pointer entered a row: `submenuId` when the row opens a submenu, else `null`. */
    onRowEnter(submenuId: string | null, event: PointerEvent): void {
      if (hovers(event)) intent.enterItem(submenuId)
    },
    onRowLeave(id: string, event: PointerEvent): void {
      if (hovers(event)) intent.leaveItem(id, pointOf(event))
    },
    onMenuPointerDown(event: PointerEvent): void {
      lastPointerType = event.pointerType
    },
    onMenuEnter(event: PointerEvent): void {
      if (hovers(event)) intent.enterMenus()
    },
    onMenuMove(event: PointerEvent): void {
      if (hovers(event)) intent.move(pointOf(event))
    },
    onMenuLeave(event: PointerEvent): void {
      if (hovers(event)) intent.leaveMenus()
    },
    onFlyoutEnter(event: PointerEvent): void {
      if (hovers(event)) intent.enterSubmenu()
    },
  }
}
