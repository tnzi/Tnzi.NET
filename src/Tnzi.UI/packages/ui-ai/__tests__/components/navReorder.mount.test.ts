/**
 * Rearranging `TSidebarNav` (`reorderable` groups) and TChatApp's pinned nav
 * (`navReorderable`, `navLayout`, `nav-reorder`).
 *
 * happy-dom lays nothing out, so the headings and rows get boxes from their
 * order: stacked from y=100, each row 30px high and each heading 20px, with no
 * space between; a group's box is its blocks'.
 */
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import type { NavGroup } from '../../src/components/layout/TSidebarNav.vue';
import { applyNavMove, type NavMove } from '../../src/headless/nav-reorder';

const { default: TSidebarNav } = await import('../../src/components/layout/TSidebarNav.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;
const realRect = Element.prototype.getBoundingClientRect;

function box(top: number, bottom: number): DOMRect {
  return { top, bottom, left: 0, right: 240, x: 0, y: top, width: 240, height: bottom - top, toJSON: () => ({}) } as DOMRect;
}

function blockBox(el: Element): DOMRect | null {
  let y = 100;
  for (const block of Array.from(document.querySelectorAll('[data-nav-block]'))) {
    const height = (block as HTMLElement).dataset.navBlock!.startsWith('head:') ? 20 : 30;
    if (block === el) return box(y, y + height);
    y += height;
  }
  return null;
}

beforeEach(() => {
  localStorage.clear();
  Object.defineProperty(window, 'innerWidth', { configurable: true, value: 1280 });
  Element.prototype.getBoundingClientRect = function (this: Element): DOMRect {
    const own = blockBox(this);
    if (own) return own;
    if (this instanceof HTMLElement && this.dataset.navGroup) {
      const boxes = Array.from(this.querySelectorAll('[data-nav-block]')).map((b) => blockBox(b)!);
      if (boxes.length === 0) return box(0, 0);
      return box(boxes[0]!.top, boxes[boxes.length - 1]!.bottom);
    }
    if (this.classList.contains('t-sidebar-nav')) return box(0, 1000);
    return realRect.call(this);
  };
});
afterEach(() => {
  Element.prototype.getBoundingClientRect = realRect;
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

function mount(render: () => ReturnType<typeof h>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => render }));
  app.mount(host);
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const row = (el: HTMLElement, id: string) => el.querySelector<HTMLElement>(`[data-nav-item="${id}"]`)!;
const order = (el: HTMLElement) => Array.from(el.querySelectorAll<HTMLElement>('[data-nav-item]')).map((n) => n.dataset.navItem);

function pointer(type: string, target: EventTarget, y: number, extra: PointerEventInit = {}): void {
  target.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 1, pointerType: 'mouse', button: 0, clientX: 50, clientY: y, ...extra }));
}

/** Long enough for the dropped row to settle (`SETTLE_MS`, 180 ms) and the move to be reported. */
const settled = () => new Promise((done) => setTimeout(done, 260));

const transformOf = (el: HTMLElement, id: string) => row(el, id).style.transform;

/** Presses on a row and drags to `y`, returning whether it lifted and followed the pointer. */
async function drag(el: HTMLElement, id: string, y: number): Promise<boolean> {
  const from = row(el, id);
  const start = from.getBoundingClientRect().top + 15;
  pointer('pointerdown', from, start);
  pointer('pointermove', window, start + 10);
  pointer('pointermove', window, y);
  await settle();
  const lifted = row(el, id).classList.contains('is-dragged') && transformOf(el, id).includes('scale');
  pointer('pointerup', window, y);
  await settled();
  await settle();
  return lifted;
}

const GROUPS: NavGroup[] = [
  {
    id: 'top',
    reorderable: true,
    menuLabel: 'Top',
    items: [
      { id: 'new', label: 'New chat', fixed: true },
      { id: 'a', label: 'Alpha' },
      { id: 'b', label: 'Beta' },
      { id: 'c', label: 'Gamma' },
    ],
  },
  { id: 'more', label: 'More', reorderable: true, menuLabel: 'More', items: [{ id: 'x', label: 'Extra' }] },
];

/** A nav that applies its own moves, as a page would. */
function mountNav(moves: NavMove[], selected: string[] = []): HTMLElement {
  const groups = ref<readonly NavGroup[]>(GROUPS);
  return mount(() =>
    h(TSidebarNav, {
      groups: groups.value,
      onReorder: (move: NavMove) => {
        moves.push(move);
        groups.value = applyNavMove(groups.value, move);
      },
      onSelect: (item: { id: string }) => selected.push(item.id),
    }),
  );
}

describe('TSidebarNav reorder: dragging', () => {
  it('lifts the row, slides the rows it passes out of the way, and reports the move once it has settled', async () => {
    const moves: NavMove[] = [];
    const selected: string[] = [];
    const el = mountNav(moves, selected);
    await settle();
    pointer('pointerdown', row(el, 'c'), 205);
    pointer('pointermove', window, 215);
    pointer('pointermove', window, 135);
    await settle();
    expect(row(el, 'c').classList.contains('is-dragged')).toBe(true);
    expect(transformOf(el, 'c')).toBe('translate3d(0, -70px, 0) scale(1.02)');
    // a and b open the gap after New chat; New chat and the More group stay.
    expect(transformOf(el, 'a')).toBe('translate3d(0, 30px, 0)');
    expect(transformOf(el, 'b')).toBe('translate3d(0, 30px, 0)');
    expect(transformOf(el, 'new')).toBe('');
    expect(transformOf(el, 'x')).toBe('');

    pointer('pointerup', window, 135);
    // The click that ends the drag is not a visit.
    row(el, 'c').click();
    expect(selected).toEqual([]);
    await settle();
    // Settling into the gap: not reported yet, the row on its way to its new place.
    expect(moves).toEqual([]);
    expect(transformOf(el, 'c')).toBe('translate3d(0, -60px, 0)');
    expect(el.querySelector('.t-sidebar-nav')!.classList.contains('is-settling')).toBe(true);

    await settled();
    await settle();
    expect(moves).toEqual([{ itemId: 'c', fromGroupId: 'top', toGroupId: 'top', index: 1 }]);
    expect(order(el)).toEqual(['new', 'c', 'a', 'b', 'x']);
    expect(el.querySelectorAll('[data-nav-block][style*="transform"]')).toHaveLength(0);
    expect(el.querySelector('.is-dragged')).toBeNull();
    row(el, 'c').click();
    expect(selected).toEqual(['c']);
  });

  it('moves an entry into another group', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    expect(await drag(el, 'a', 265)).toBe(true);
    expect(moves).toEqual([{ itemId: 'a', fromGroupId: 'top', toGroupId: 'more', index: 1 }]);
    expect(order(el)).toEqual(['new', 'b', 'c', 'x', 'a']);
  });

  it('drops onto a folded group at its end, lighting its heading', async () => {
    const moves: NavMove[] = [];
    const groups = ref<readonly NavGroup[]>([GROUPS[0]!, { ...GROUPS[1]!, collapsible: true, defaultCollapsed: true }]);
    const el = mount(() =>
      h(TSidebarNav, {
        groups: groups.value,
        onReorder: (move: NavMove) => {
          moves.push(move);
          groups.value = applyNavMove(groups.value, move);
        },
      }),
    );
    await settle();
    pointer('pointerdown', row(el, 'a'), 145);
    pointer('pointermove', window, 155);
    pointer('pointermove', window, 205);
    await settle();
    expect(el.querySelector('[data-nav-group="more"]')!.classList.contains('is-drop-target')).toBe(true);
    pointer('pointerup', window, 205);
    await settled();
    await settle();
    expect(moves).toEqual([{ itemId: 'a', fromGroupId: 'top', toGroupId: 'more', index: 1 }]);
  });

  it('keeps a fixed entry in place: it does not lift, and a drop above it lands just below it', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    expect(await drag(el, 'new', 200)).toBe(false);
    expect(moves).toEqual([]);
    await drag(el, 'b', 105);
    expect(moves).toEqual([{ itemId: 'b', fromGroupId: 'top', toGroupId: 'top', index: 1 }]);
    expect(order(el)).toEqual(['new', 'b', 'a', 'c', 'x']);
  });

  it('dropping where it started reports nothing', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    expect(await drag(el, 'b', 170)).toBe(true);
    expect(moves).toEqual([]);
  });

  it('cancels a drag on Escape: everything slides back and nothing is reported', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    pointer('pointerdown', row(el, 'c'), 205);
    pointer('pointermove', window, 135);
    await settle();
    expect(transformOf(el, 'a')).not.toBe('');
    const escape = new KeyboardEvent('keydown', { key: 'Escape', cancelable: true });
    window.dispatchEvent(escape);
    expect(escape.defaultPrevented).toBe(true);
    await settle();
    expect(transformOf(el, 'a')).toBe('');
    expect(transformOf(el, 'c')).toBe('translate3d(0, 0px, 0)');
    pointer('pointerup', window, 135);
    await settled();
    await settle();
    expect(moves).toEqual([]);
    expect(el.querySelector('.is-dragged')).toBeNull();
  });

  it('does nothing in a group that is not reorderable', async () => {
    const moves: NavMove[] = [];
    const el = mount(() => h(TSidebarNav, { groups: [{ id: 'g', items: [{ id: 'a', label: 'A' }, { id: 'b', label: 'B' }] }], onReorder: (m: NavMove) => moves.push(m) }));
    await settle();
    expect(await drag(el, 'b', 105)).toBe(false);
    expect(moves).toEqual([]);
  });
});

describe('TSidebarNav reorder: keyboard and menu', () => {
  it('moves the focused entry with Alt+Up / Alt+Down, keeps focus on it and announces where it is', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    const b = row(el, 'b');
    b.focus();
    b.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(moves).toEqual([{ itemId: 'b', fromGroupId: 'top', toGroupId: 'top', index: 1 }]);
    expect(order(el)).toEqual(['new', 'b', 'a', 'c', 'x']);
    expect(el.querySelector('[data-nav-announce]')!.textContent).toBe('Moved to position 2');
    expect(document.activeElement).toBe(row(el, 'b'));

    // Up again would pass New chat: nothing happens.
    row(el, 'b').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(moves).toHaveLength(1);

    // Plain arrows are left alone.
    row(el, 'b').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    await settle();
    expect(moves).toHaveLength(1);
  });

  it('offers move up, move down and a Move to list of the groups in the row menu', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    row(el, 'a').dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 150 }));
    await settle();
    const up = document.querySelector<HTMLButtonElement>('[data-nav-move="up"]')!;
    const down = document.querySelector<HTMLButtonElement>('[data-nav-move="down"]')!;
    expect(up.textContent).toContain('Move up');
    expect(up.disabled || up.getAttribute('aria-disabled') === 'true').toBe(true);
    expect(down.textContent).toContain('Move down');
    // The groups are in the "Move to" submenu; the entry's own is the current one.
    expect(document.querySelector('[data-nav-move="more"]')).toBeNull();
    const moveTo = document.querySelector<HTMLButtonElement>('[data-nav-move-to]')!;
    expect(moveTo.getAttribute('aria-haspopup')).toBe('menu');
    moveTo.click();
    await settle();
    expect(document.querySelector('[data-menu-submenu-panel="nav-move-to"]')).not.toBeNull();
    const top = document.querySelector<HTMLButtonElement>('[data-nav-move="top"]')!;
    expect(top.textContent).toContain('Top');
    expect(top.disabled).toBe(true);
    const more = document.querySelector<HTMLButtonElement>('[data-nav-move="more"]')!;
    expect(more.textContent).toContain('More');
    more.click();
    await settle();
    expect(moves).toEqual([{ itemId: 'a', fromGroupId: 'top', toGroupId: 'more', index: 1 }]);
    expect(el.querySelector('[data-nav-announce]')!.textContent).toBe('Moved to More, position 2');
  });

  it('opens no menu on a fixed entry', async () => {
    const el = mountNav([]);
    await settle();
    const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 110 });
    row(el, 'new').dispatchEvent(event);
    await settle();
    expect(event.defaultPrevented).toBe(false);
    expect(document.querySelector('[data-nav-move]')).toBeNull();
  });
});

describe('TChatApp navReorderable', () => {
  const mainNav = [
    { id: 'a', label: 'Alpha', icon: 'lucide:folder' },
    { id: 'b', label: 'Beta', icon: 'lucide:folder' },
    { id: 'c', label: 'Gamma', icon: 'lucide:folder' },
  ];

  it('arranges the pinned nav by navLayout and reports the new layout after a move', async () => {
    const events: Array<[NavMove, unknown]> = [];
    localStorage.setItem('test-nav-reorder', 'expanded');
    const el = mount(() =>
      h(TChatApp, {
        sidebarStorageKey: 'test-nav-reorder',
        autoApplyTheme: false,
        mainNav,
        navReorderable: true,
        navLayout: { main: ['c', 'gone'], more: ['b'] },
        onNavReorder: (move: NavMove, layout: unknown) => events.push([move, layout]),
      }),
    );
    await settle();
    const sidebar = el.querySelector<HTMLElement>('.t-collapsible-sidebar')!;
    const pinned = Array.from(sidebar.querySelectorAll<HTMLElement>('[data-nav-group="__primary"] [data-nav-item]')).map((n) => n.dataset.navItem);
    expect(pinned).toEqual(['__new-chat', 'c', 'a']);
    expect(sidebar.querySelector('[data-nav-group="__more"]')!.textContent).toContain('More');

    row(sidebar, 'c').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(events).toEqual([
      [{ itemId: 'c', fromGroupId: '__primary', toGroupId: '__primary', index: 2 }, { main: ['a', 'c'], groups: [], more: ['b'], hidden: [] }],
    ]);

    row(sidebar, '__new-chat').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(events).toHaveLength(1);
  });

  it('shows no More group and moves nothing without navReorderable', async () => {
    localStorage.setItem('test-nav-reorder', 'expanded');
    const events: unknown[] = [];
    const el = mount(() =>
      h(TChatApp, { sidebarStorageKey: 'test-nav-reorder', autoApplyTheme: false, mainNav, onNavReorder: (m: unknown) => events.push(m) }),
    );
    await settle();
    expect(el.querySelector('[data-nav-group="__more"]')).toBeNull();
    row(el, 'b').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(events).toEqual([]);
  });
});
