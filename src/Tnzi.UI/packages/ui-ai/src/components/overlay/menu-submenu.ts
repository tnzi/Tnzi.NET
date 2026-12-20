/**
 * Submenus of a menu built from entries (`TContextMenu`): the host side that
 * `TMenuSubmenu` entries find through `inject`.
 *
 * It is the account menu's submenu (`TUserMenu`, `menu-flyout.ts`) for a menu
 * whose entries are components rather than data. With a mouse a submenu flies
 * out beside the menu: resting the pointer on its entry opens it, the pointer
 * may cut diagonally into it, and it closes a moment after the pointer has
 * left both. With a finger, on a narrow screen, or after a tap on a hybrid
 * laptop's touch screen, it opens in the menu's place under a back row
 * ("drilled"). From the keyboard: Right, Enter or Space open it and focus its
 * first entry; Left or Escape close it and focus its entry again.
 *
 * One level: an entry inside a submenu does not open another.
 */
import { computed, nextTick, ref, watch, type InjectionKey, type Ref } from 'vue'
import { useMenuFlyout } from './menu-flyout'
import { MENU_ITEM_SELECTOR, menuItems } from './menu-keys'

/** On the entry that opens a submenu: its id. */
export const SUBMENU_TRIGGER_ATTR = 'data-menu-submenu-trigger'
/** On the element that holds a submenu's entries (the fly-out, or the drilled level). */
export const SUBMENU_PANEL_ATTR = 'data-menu-submenu-panel'

export interface MenuSubmenuHost {
  /** The id of the submenu flown out beside the menu, or `null`. */
  readonly flyoutId: Readonly<Ref<string | null>>
  /** False until the open fly-out has been placed (hide it until then). */
  readonly flyoutPlaced: Readonly<Ref<boolean>>
  /** The id of the submenu opened in the menu's place, or `null`. */
  readonly drilledId: Readonly<Ref<string | null>>
  /** Where the open fly-out's element is registered (one is open at a time). */
  readonly setPanel: (el: HTMLElement) => void
  /** A fly-out's element goes away: forgotten unless another has taken its place. */
  readonly clearPanel: (el: HTMLElement) => void
  /** An activation of the entry (a click, a tap, Enter): `fromKeyboard` moves focus into it. */
  readonly activate: (id: string, fromKeyboard: boolean) => void
  /** Closes the open submenu; `returnFocus` focuses its entry again. */
  readonly closeSubmenu: (returnFocus: boolean) => void
  readonly onRowEnter: (submenuId: string | null, event: PointerEvent) => void
  readonly onRowLeave: (id: string, event: PointerEvent) => void
  readonly onFlyoutEnter: (event: PointerEvent) => void
}

export const MENU_SUBMENU_HOST: InjectionKey<MenuSubmenuHost> = Symbol('t-menu-submenu-host')

export interface MenuSubmenuHostOptions {
  /** Whether the menu is open; closing it closes any submenu. */
  readonly menuOpen: Ref<boolean>
  /** The menu's root (an element that holds its panel). */
  readonly root: () => HTMLElement | null
}

/** A row of the menu: an entry, wherever its pointer event started. */
function rowOf(target: EventTarget | null): HTMLElement | null {
  return target instanceof Element ? target.closest<HTMLElement>(MENU_ITEM_SELECTOR) : null
}

export function createMenuSubmenuHost(options: MenuSubmenuHostOptions) {
  const panel = ref<HTMLElement | null>(null)
  const drilledId = ref<string | null>(null)

  function triggerOf(id: string): HTMLElement | null {
    const rows = options.root()?.querySelectorAll<HTMLElement>(`[${SUBMENU_TRIGGER_ATTR}]`) ?? []
    return Array.from(rows).find((el) => el.getAttribute(SUBMENU_TRIGGER_ATTR) === id) ?? null
  }

  const flyout = useMenuFlyout({ menuOpen: options.menuOpen, panel, itemElement: triggerOf })

  watch(options.menuOpen, (isOpen) => {
    if (!isOpen) drilledId.value = null
  })
  watch(flyout.flyoutMode, () => (drilledId.value = null))

  /** The element holding the open submenu's entries, if one is open. */
  function openPanel(): HTMLElement | null {
    const id = flyout.openId.value ?? drilledId.value
    if (id === null) return null
    return options.root()?.querySelector<HTMLElement>(`[${SUBMENU_PANEL_ATTR}="${CSS.escape(id)}"]`) ?? null
  }

  /* The checked entry when there is one, as a native select does; else the first. */
  function focusFirstIn(container: HTMLElement | null): void {
    const rows = menuItems(container)
    ;(rows.find((el) => el.getAttribute('aria-checked') === 'true') ?? rows[0])?.focus()
  }

  async function activate(id: string, fromKeyboard: boolean): Promise<void> {
    if (flyout.flies()) {
      drilledId.value = null
      flyout.openNow(id)
      if (!fromKeyboard) return
      await nextTick()
      flyout.place()
      await nextTick()
      focusFirstIn(panel.value)
      return
    }
    flyout.close()
    drilledId.value = id
    if (fromKeyboard) {
      await nextTick()
      focusFirstIn(openPanel())
    }
  }

  function closeSubmenu(returnFocus: boolean): void {
    const id = flyout.openId.value ?? drilledId.value
    flyout.close()
    drilledId.value = null
    if (returnFocus && id !== null) void nextTick(() => triggerOf(id)?.focus())
  }

  const isOpen = computed(() => flyout.openId.value !== null || drilledId.value !== null)

  /**
   * The entries Up / Down move between: the open submenu's while focus is in
   * it (or while it fills the menu), else the menu's own, without any
   * submenu's.
   */
  function levelItems(): HTMLElement[] {
    const sub = openPanel()
    const active = typeof document === 'undefined' ? null : document.activeElement
    if (drilledId.value !== null && sub) {
      /* The back row is part of the drilled level. */
      const level = sub.closest<HTMLElement>('[data-menu-submenu]')
      return menuItems(level)
    }
    if (sub && active instanceof Node && sub.contains(active)) return menuItems(sub)
    return menuItems(options.root()).filter((el) => !el.closest(`[${SUBMENU_PANEL_ATTR}]`))
  }

  /**
   * The submenu keys, before the menu's own: Right on an entry with a submenu
   * opens it; Left and Escape close the open one. True when the key was taken.
   */
  function onKeydown(event: KeyboardEvent): boolean {
    if (event.isComposing) return false
    const target = event.target instanceof HTMLElement ? event.target : null
    if (event.key === 'ArrowRight' && target?.hasAttribute(SUBMENU_TRIGGER_ATTR)) {
      void activate(target.getAttribute(SUBMENU_TRIGGER_ATTR)!, true)
      return true
    }
    if (!isOpen.value) return false
    const sub = openPanel()
    const inSub = drilledId.value !== null || (!!sub && !!target && sub.contains(target))
    if (event.key === 'Escape' || (event.key === 'ArrowLeft' && inSub)) {
      closeSubmenu(true)
      return true
    }
    return false
  }

  /* Rows of the menu that open no submenu: resting on one closes an open fly-out. */
  function onMenuPointerOver(event: PointerEvent): void {
    const row = rowOf(event.target)
    if (!row || row.hasAttribute(SUBMENU_TRIGGER_ATTR) || row.closest(`[${SUBMENU_PANEL_ATTR}]`)) return
    if (event.relatedTarget instanceof Node && row.contains(event.relatedTarget)) return
    flyout.onRowEnter(null, event)
  }

  const host: MenuSubmenuHost = {
    flyoutId: flyout.openId,
    flyoutPlaced: flyout.placed,
    drilledId,
    setPanel: (el) => (panel.value = el),
    clearPanel: (el) => {
      if (panel.value === el) panel.value = null
    },
    activate: (id, fromKeyboard) => void activate(id, fromKeyboard),
    closeSubmenu,
    onRowEnter: flyout.onRowEnter,
    onRowLeave: flyout.onRowLeave,
    onFlyoutEnter: flyout.onFlyoutEnter,
  }

  return {
    host,
    isOpen,
    drilledId,
    levelItems,
    onKeydown,
    /** The menu's pointer events, by event name: `v-on` them on the menu's panel. */
    menuListeners: {
      pointerdown: flyout.onMenuPointerDown,
      pointerenter: flyout.onMenuEnter,
      pointermove: flyout.onMenuMove,
      pointerleave: flyout.onMenuLeave,
      pointerover: onMenuPointerOver,
    },
  }
}
