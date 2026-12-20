/**
 * `TSidebarNav` inline groups (`NavGroup.inline`): one row of the run above
 * them that opens their entries in place, and TChatApp's "More" drawn that way.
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

beforeEach(() => {
  localStorage.clear();
  Object.defineProperty(window, 'innerWidth', { configurable: true, value: 1280 });
  /* happy-dom lays nothing out: rows are 30px apart from y=100; a group spans
     from 10px above its first row to its last (its toggle row included). */
  Element.prototype.getBoundingClientRect = function (this: Element): DOMRect {
    const rows = Array.from(document.querySelectorAll('[data-nav-item], [data-nav-toggle]'));
    const at = rows.indexOf(this);
    if (at >= 0) return box(100 + at * 30, 130 + at * 30);
    if (this instanceof HTMLElement && this.dataset.navGroup) {
      const own = Array.from(this.querySelectorAll('[data-nav-item], [data-nav-toggle]')).map((row) => rows.indexOf(row));
      if (own.length === 0) return box(0, 0);
      return box(90 + own[0]! * 30, 130 + own[own.length - 1]! * 30);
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

const GROUPS: NavGroup[] = [
  { id: 'top', reorderable: true, items: [{ id: 'a', label: 'Alpha' }, { id: 'b', label: 'Beta' }] },
  {
    id: 'more',
    label: 'More',
    icon: 'lucide:ellipsis',
    inline: true,
    defaultCollapsed: true,
    reorderable: true,
    menuLabel: 'More',
    items: [
      { id: 'x', label: 'Extra', badge: 2, badgeTone: 'warning' },
      { id: 'y', label: 'Other', badge: 3 },
    ],
  },
];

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

const isShown = (el: HTMLElement | null) => !!el && (el.closest('.t-sidebar-nav__items') as HTMLElement).style.display !== 'none';

describe('TSidebarNav inline group', () => {
  it('is one row with no heading, a disclosure that opens its entries in place', async () => {
    const selected: string[] = [];
    const el = mountNav([], selected);
    await settle();
    const group = el.querySelector<HTMLElement>('[data-nav-group="more"]')!;
    expect(group.classList.contains('t-sidebar-nav__group--inline')).toBe(true);
    expect(group.querySelector('.t-sidebar-heading')).toBeNull();

    const toggle = group.querySelector<HTMLButtonElement>('[data-nav-toggle]')!;
    expect(toggle.tagName).toBe('BUTTON');
    expect(toggle.classList.contains('t-sidebar-nav__item')).toBe(true);
    expect(toggle.textContent).toContain('More');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(isShown(group.querySelector('[data-nav-item="x"]'))).toBe(false);

    // Folded, the row sums up the entries' badges in the most urgent tone.
    const summary = toggle.querySelector<HTMLElement>('[data-group-badge]')!;
    expect(summary.textContent).toBe('5');
    expect(summary.dataset.badgeTone).toBe('warning');
    expect(toggle.getAttribute('aria-label')).toContain('Expand More');

    toggle.click();
    await settle();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(toggle.querySelector('[data-group-badge]')).toBeNull();
    const x = group.querySelector<HTMLButtonElement>('[data-nav-item="x"]')!;
    expect(isShown(x)).toBe(true);
    expect(x.textContent).toContain('2');
    x.click();
    expect(selected).toEqual(['x']);

    // The toggle is not an entry: it is never dragged or offered a move menu.
    const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true });
    toggle.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(false);
  });

  it('takes a dragged entry dropped on its folded row, at the end', async () => {
    const moves: NavMove[] = [];
    const el = mountNav(moves);
    await settle();
    const a = el.querySelector<HTMLElement>('[data-nav-item="a"]')!;
    const toggleTop = el.querySelector<HTMLElement>('[data-nav-toggle]')!.getBoundingClientRect().top;
    const pointer = (type: string, target: EventTarget, y: number) =>
      target.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 1, pointerType: 'mouse', button: 0, clientX: 50, clientY: y }));
    pointer('pointerdown', a, 115);
    pointer('pointermove', window, 125);
    pointer('pointermove', window, toggleTop + 15);
    await settle();
    expect(el.querySelector('[data-nav-group="more"]')!.classList.contains('is-drop-target')).toBe(true);
    pointer('pointerup', window, toggleTop + 15);
    // Reported once the row has settled onto the folded row (180 ms).
    await new Promise((done) => setTimeout(done, 260));
    await settle();
    expect(moves).toEqual([{ itemId: 'a', fromGroupId: 'top', toGroupId: 'more', index: 2 }]);
  });

  it('still offers a folded, empty inline group in the move menu', async () => {
    const moves: NavMove[] = [];
    const groups = ref<readonly NavGroup[]>([GROUPS[0]!, { ...GROUPS[1]!, items: [] }]);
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
    expect(el.querySelector('[data-nav-toggle]')).not.toBeNull();
    el.querySelector<HTMLElement>('[data-nav-item="b"]')!.dispatchEvent(
      new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 140 }),
    );
    await settle();
    document.querySelector<HTMLButtonElement>('[data-nav-move-to]')!.click();
    await settle();
    document.querySelector<HTMLButtonElement>('[data-nav-move="more"]')!.click();
    await settle();
    expect(moves).toEqual([{ itemId: 'b', fromGroupId: 'top', toGroupId: 'more', index: 0 }]);
  });
});

describe('TChatApp More', () => {
  it('is a folded row at the end of the pinned run, not a titled section', async () => {
    localStorage.setItem('test-nav-more', 'expanded');
    const el = mount(() =>
      h(TChatApp, {
        sidebarStorageKey: 'test-nav-more',
        autoApplyTheme: false,
        mainNav: [
          { id: 'a', label: 'Alpha', icon: 'lucide:folder' },
          { id: 'b', label: 'Beta', icon: 'lucide:folder', badge: 4 },
        ],
        navReorderable: true,
        navLayout: { main: ['a'], more: ['b'] },
      }),
    );
    await settle();
    const sidebar = el.querySelector<HTMLElement>('.t-collapsible-sidebar')!;
    const more = sidebar.querySelector<HTMLElement>('[data-nav-group="__more"]')!;
    expect(more.classList.contains('t-sidebar-nav__group--inline')).toBe(true);
    expect(more.querySelector('.t-sidebar-heading')).toBeNull();
    const toggle = more.querySelector<HTMLButtonElement>('[data-nav-toggle]')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.querySelector('[data-group-badge]')!.textContent).toBe('4');

    toggle.click();
    await settle();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(isShown(more.querySelector('[data-nav-item="b"]'))).toBe(true);
  });
});
