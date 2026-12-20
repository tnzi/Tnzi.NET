/**
 * The person's own nav groups and hidden entries: `TSidebarNav` (`sortable`,
 * `editable`, `hideWhenEmpty`, `hiddenEntries`, `canCreateGroup`) and
 * TChatApp's pinned nav (`navLayout.groups` / `.hidden`, `navCustomGroups`,
 * `nav-layout-change`), plus `TNavGroupDialog` and `TIconPicker`.
 *
 * happy-dom lays nothing out, so the visible headings and rows get boxes from
 * their order: stacked from y=100, each row 30px high and each heading 20px,
 * with no space between; a group's box is its visible blocks'.
 */
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import type { NavGroup } from '../../src/components/layout/TSidebarNav.vue';
import { applyNavGroupMove, applyNavMove, type NavGroupMove, type NavMove } from '../../src/headless/nav-reorder';
import type { ChatNavLayout } from '../../src/headless/nav-layout';

const { default: TSidebarNav } = await import('../../src/components/layout/TSidebarNav.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { default: TNavGroupDialog } = await import('../../src/components/layout/TNavGroupDialog.vue');
const { default: TIconPicker } = await import('../../src/components/controls/TIconPicker.vue');

let app: App | null = null;
let host: HTMLElement | null = null;
const realRect = Element.prototype.getBoundingClientRect;

function box(top: number, bottom: number): DOMRect {
  return { top, bottom, left: 0, right: 240, x: 0, y: top, width: 240, height: bottom - top, toJSON: () => ({}) } as DOMRect;
}

const visible = (el: Element) => !el.closest('[style*="display: none"]');

function blockBox(el: Element): DOMRect | null {
  let y = 100;
  for (const block of Array.from(document.querySelectorAll('[data-nav-block]')).filter(visible)) {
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
      const boxes = Array.from(this.querySelectorAll('[data-nav-block]')).filter(visible).map((b) => blockBox(b)!);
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
const settled = () => new Promise((done) => setTimeout(done, 260));

const row = (el: ParentNode, id: string) => el.querySelector<HTMLElement>(`[data-nav-item="${id}"]`)!;
const toggle = (el: ParentNode, groupId: string) => el.querySelector<HTMLElement>(`[data-nav-group="${groupId}"] [data-nav-toggle]`)!;
const order = (el: ParentNode) => Array.from(el.querySelectorAll<HTMLElement>('[data-nav-group]')).map((n) => n.dataset.navGroup);
const menuButton = (selector: string) => document.querySelector<HTMLButtonElement>(selector);
const contextMenu = (target: Element) => {
  const event = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 150 });
  target.dispatchEvent(event);
  return event;
};

function pointer(type: string, target: EventTarget, y: number, extra: PointerEventInit = {}): void {
  target.dispatchEvent(new PointerEvent(type, { bubbles: true, cancelable: true, pointerId: 1, pointerType: 'mouse', button: 0, clientX: 50, clientY: y, ...extra }));
}

const GROUPS: NavGroup[] = [
  { id: 'top', reorderable: true, menuLabel: 'Top', items: [{ id: 'new', label: 'New chat', fixed: true }, { id: 'a', label: 'Alpha' }, { id: 'b', label: 'Beta' }] },
  { id: 'g1', label: 'Work', icon: 'lucide:briefcase', inline: true, reorderable: true, sortable: true, editable: true, items: [{ id: 'c', label: 'Gamma' }] },
  { id: 'g2', label: 'Home', icon: 'lucide:house', inline: true, reorderable: true, sortable: true, editable: true, items: [{ id: 'd', label: 'Delta' }] },
  { id: 'g3', label: 'Empty', icon: 'lucide:folder', inline: true, reorderable: true, sortable: true, editable: true, hideWhenEmpty: true, items: [] },
  { id: 'more', label: 'More', inline: true, reorderable: true, defaultCollapsed: true, items: [{ id: 'x', label: 'Extra' }] },
  { id: 'hidden', label: 'Hidden', inline: true, reorderable: true, defaultCollapsed: true, hideWhenEmpty: true, hiddenEntries: true, showTo: 'more', items: [{ id: 'h', label: 'Hush' }] },
];

interface Events {
  moves: NavMove[];
  groupMoves: NavGroupMove[];
  created: number;
  edited: string[];
  deleted: string[];
}

function mountNav(events: Events, groupsIn: NavGroup[] = GROUPS, canCreateGroup = true): HTMLElement {
  const groups = ref<readonly NavGroup[]>(groupsIn);
  return mount(() =>
    h(TSidebarNav, {
      groups: groups.value,
      canCreateGroup,
      onReorder: (move: NavMove) => {
        events.moves.push(move);
        groups.value = applyNavMove(groups.value, move);
      },
      onGroupReorder: (move: NavGroupMove) => {
        events.groupMoves.push(move);
        groups.value = applyNavGroupMove(groups.value, move);
      },
      onGroupCreate: () => (events.created += 1),
      onGroupEdit: (id: string) => events.edited.push(id),
      onGroupDelete: (id: string) => events.deleted.push(id),
    }),
  );
}
const noEvents = (): Events => ({ moves: [], groupMoves: [], created: 0, edited: [], deleted: [] });

describe('TSidebarNav: the person’s groups and hidden entries', () => {
  it('draws no empty hideWhenEmpty group, but lists it in the Move to submenu', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    expect(order(el)).toEqual(['top', 'g1', 'g2', 'more']);
    contextMenu(row(el, 'a'));
    await settle();
    // Closed until opened: no destination is drawn under it.
    expect(menuButton('[data-nav-move="top"]')).toBeNull();
    const moveTo = menuButton('[data-nav-move-to]')!;
    expect(moveTo.getAttribute('aria-haspopup')).toBe('menu');
    moveTo.click();
    await settle();
    const panel = document.querySelector<HTMLElement>('[data-menu-submenu-panel="nav-move-to"]')!;
    const listed = Array.from(panel.querySelectorAll<HTMLElement>('[data-nav-move]')).map((b) => b.textContent!.trim());
    expect(listed).toEqual(['Top', 'Work', 'Home', 'Empty', 'More']);
    menuButton('[data-nav-move="g3"]')!.click();
    await settle();
    expect(events.moves).toEqual([{ itemId: 'a', fromGroupId: 'top', toGroupId: 'g3', index: 0 }]);
    expect(order(el)).toEqual(['top', 'g1', 'g2', 'g3', 'more']);
  });

  it('hides an entry from its menu and shows it again from the Hidden submenu', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    row(el, 'b').querySelector<HTMLElement>('.t-sidebar-nav__item')?.focus();
    contextMenu(row(el, 'b'));
    await settle();
    menuButton('[data-nav-hide]')!.click();
    await settle();
    expect(events.moves).toEqual([{ itemId: 'b', fromGroupId: 'top', toGroupId: 'hidden', index: 1 }]);
    expect(el.querySelector('[data-nav-announce]')!.textContent).toBe('Moved to Hidden, position 2');
    // Its row is gone: focus goes to the entry before it (none after it in the run).
    await settle();
    expect(el.querySelector('[data-nav-item="b"]')).toBeNull();
    expect(document.activeElement?.closest('[data-nav-item]')?.getAttribute('data-nav-item')).toBe('a');

    contextMenu(row(el, 'a'));
    await settle();
    menuButton('[data-nav-hidden]')!.click();
    await settle();
    const shown = Array.from(document.querySelectorAll<HTMLElement>('[data-menu-submenu-panel="nav-hidden"] [data-nav-show]'));
    expect(shown.map((b) => b.dataset.navShow)).toEqual(['h', 'b']);
    expect(shown.map((b) => b.getAttribute('role'))).toEqual(['menuitemcheckbox', 'menuitemcheckbox']);
    expect(shown.map((b) => b.getAttribute('aria-checked'))).toEqual(['true', 'true']);
    expect(shown[0]!.querySelector('.t-popover-menu__item-check')).not.toBeNull();
    // Unchecking one shows it again, at the end of More.
    shown[0]!.click();
    await settle();
    expect(events.moves[1]).toEqual({ itemId: 'h', fromGroupId: 'hidden', toGroupId: 'more', index: 1 });
    expect(document.querySelector('[data-context-menu]')).toBeNull();
  });

  it('never draws the hidden entries, and offers Hidden in every menu of the nav', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    expect(el.querySelector('[data-nav-group="hidden"]')).toBeNull();
    expect(el.querySelector('[data-nav-item="h"]')).toBeNull();
    expect(el.textContent).not.toContain('Hush');
    for (const target of [row(el, 'a'), toggle(el, 'g1'), toggle(el, 'more'), row(el, 'new')]) {
      contextMenu(target);
      await settle();
      expect(menuButton('[data-nav-hidden]')?.textContent).toContain('Hidden');
      document.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      await settle();
    }
  });

  it('offers no Hidden item while nothing is hidden', async () => {
    const groups = GROUPS.map((g) => (g.hiddenEntries ? { ...g, items: [] } : g));
    const el = mountNav(noEvents(), groups);
    await settle();
    for (const target of [row(el, 'a'), toggle(el, 'g1'), row(el, 'new')]) {
      contextMenu(target);
      await settle();
      expect(menuButton('[data-nav-hide]') ?? menuButton('[data-nav-group-create]')).not.toBeNull();
      expect(menuButton('[data-nav-hidden]')).toBeNull();
      document.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
      await settle();
    }
  });

  it('opens the Move to submenu with Right and closes it with Left and Escape, focus following', async () => {
    const el = mountNav(noEvents());
    await settle();
    contextMenu(row(el, 'a'));
    await settle();
    const moveTo = menuButton('[data-nav-move-to]')!;
    moveTo.focus();
    moveTo.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    await settle();
    // The entry's own group is the current one, checked: focus starts there (a native select does too, but it is disabled).
    const panel = document.querySelector<HTMLElement>('[data-menu-submenu-panel="nav-move-to"]')!;
    expect(panel.contains(document.activeElement)).toBe(true);
    const first = document.activeElement as HTMLElement;
    first.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    expect(panel.contains(document.activeElement)).toBe(true);
    expect(document.activeElement).not.toBe(first);
    (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true }));
    await settle();
    expect(document.querySelector('[data-menu-submenu-panel="nav-move-to"]')).toBeNull();
    expect(document.activeElement).toBe(menuButton('[data-nav-move-to]'));
    // Enter opens it too; Escape closes only the submenu.
    menuButton('[data-nav-move-to]')!.click();
    await settle();
    (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await settle();
    expect(document.querySelector('[data-context-menu]')).not.toBeNull();
    expect(document.querySelector('[data-menu-submenu-panel="nav-move-to"]')).toBeNull();
    expect(document.activeElement).toBe(menuButton('[data-nav-move-to]'));
  });

  it('moves a group with Alt+Up / Alt+Down on its row and keeps focus on it', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    toggle(el, 'g1').focus();
    toggle(el, 'g1').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(events.groupMoves).toEqual([{ groupId: 'g1', index: 1 }]);
    expect(order(el)).toEqual(['top', 'g2', 'g1', 'more']);
    expect(document.activeElement).toBe(toggle(el, 'g1'));
    // More is not sortable: nothing moves it, and nothing passes it.
    toggle(el, 'more').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    expect(events.groupMoves).toHaveLength(1);
  });

  it('drags a group below the next one: the groups slide, and the move is reported after it settles', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    // Laid out: top 100..190 (three rows), g1 190..240 (row + Gamma), g2 240..290, more 290..310.
    const g1 = el.querySelector<HTMLElement>('[data-nav-group="g1"]')!;
    pointer('pointerdown', toggle(el, 'g1'), 200);
    pointer('pointermove', window, 210);
    pointer('pointermove', window, 280);
    await settle();
    expect(g1.classList.contains('is-dragged-group')).toBe(true);
    expect(g1.style.transform).toBe('translate3d(0, 50px, 0) scale(1.02)');
    expect(el.querySelector<HTMLElement>('[data-nav-group="g2"]')!.style.transform).toBe('translate3d(0, -50px, 0)');
    expect(el.querySelector<HTMLElement>('[data-nav-group="more"]')!.style.transform).toBe('');
    pointer('pointerup', window, 280);
    // The click that ends the drag does not fold the group.
    toggle(el, 'g1').click();
    await settle();
    expect(events.groupMoves).toEqual([]);
    await settled();
    await settle();
    expect(events.groupMoves).toEqual([{ groupId: 'g1', index: 1 }]);
    expect(order(el)).toEqual(['top', 'g2', 'g1', 'more']);
    expect(toggle(el, 'g1').getAttribute('aria-expanded')).toBe('true');
    expect(el.querySelector('[data-nav-sortable][style*="transform"]')).toBeNull();
  });

  it('keeps a dragged group among the sortable ones and lets Escape cancel it', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    pointer('pointerdown', toggle(el, 'g2'), 250);
    pointer('pointermove', window, 900);
    await settle();
    // Never past More: g2 stays where it is, at the end of the sortable run.
    expect(el.querySelector<HTMLElement>('[data-nav-group="g2"]')!.style.transform).toBe('translate3d(0, 0px, 0) scale(1.02)');
    pointer('pointermove', window, 150);
    await settle();
    expect(el.querySelector<HTMLElement>('[data-nav-group="g1"]')!.style.transform).toBe('translate3d(0, 50px, 0)');
    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }));
    await settled();
    await settle();
    expect(events.groupMoves).toEqual([]);
    expect(el.querySelector('.is-dragged-group')).toBeNull();
  });

  it('offers up, down, Edit, Delete and New group on a group of the person’s own', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    expect(contextMenu(toggle(el, 'g2')).defaultPrevented).toBe(true);
    await settle();
    expect(document.querySelector('.t-popover-menu')!.textContent).toContain('Home');
    expect(menuButton('[data-nav-group-move="up"]')!.disabled).toBe(false);
    expect(menuButton('[data-nav-group-move="down"]')!.disabled).toBe(false);
    menuButton('[data-nav-group-move="up"]')!.click();
    await settle();
    expect(events.groupMoves).toEqual([{ groupId: 'g2', index: 0 }]);

    contextMenu(toggle(el, 'g2'));
    await settle();
    menuButton('[data-nav-group-edit]')!.click();
    await settle();
    expect(events.edited).toEqual(['g2']);

    contextMenu(toggle(el, 'g1'));
    await settle();
    menuButton('[data-nav-group-delete]')!.click();
    await settle();
    expect(events.deleted).toEqual(['g1']);

    contextMenu(toggle(el, 'g1'));
    await settle();
    menuButton('[data-nav-group-create]')!.click();
    await settle();
    expect(events.created).toBe(1);
  });

  it('offers only New group and Hidden on More, and on the nav and a fixed entry', async () => {
    const events = noEvents();
    const el = mountNav(events);
    await settle();
    contextMenu(toggle(el, 'more'));
    await settle();
    expect(menuButton('[data-nav-group-edit]')).toBeNull();
    expect(menuButton('[data-nav-group-move="up"]')).toBeNull();
    menuButton('[data-nav-group-create]')!.click();
    await settle();

    contextMenu(row(el, 'new'));
    await settle();
    expect(menuButton('[data-nav-move-to]')).toBeNull();
    expect(menuButton('[data-nav-hide]')).toBeNull();
    menuButton('[data-nav-group-create]')!.click();
    await settle();
    expect(events.created).toBe(2);
  });

  it('opens no menu on More or a fixed entry without canCreateGroup or hidden entries', async () => {
    const groups = GROUPS.map((g) => (g.hiddenEntries ? { ...g, items: [] } : g));
    const el = mountNav(noEvents(), groups, false);
    await settle();
    expect(contextMenu(toggle(el, 'more')).defaultPrevented).toBe(false);
    expect(contextMenu(row(el, 'new')).defaultPrevented).toBe(false);
    await settle();
    expect(menuButton('[data-nav-group-create]')).toBeNull();
  });
});

describe('TChatApp: the person’s groups and hidden entries', () => {
  const mainNav = ['a', 'b', 'c', 'd', 'e'].map((id) => ({ id, label: id.toUpperCase(), icon: 'lucide:folder' }));
  const layout: ChatNavLayout = {
    main: ['a'],
    groups: [
      { id: 'work', label: 'Work', icon: 'lucide:briefcase', items: ['b'] },
      { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: ['gone'] },
      { id: 'home', label: 'Home', icon: 'lucide:house', items: ['c'] },
    ],
    more: ['d'],
    hidden: ['e'],
  };

  function mountApp(props: Record<string, unknown>, mode = 'expanded') {
    localStorage.setItem('test-nav-groups', mode);
    const changes: unknown[] = [];
    const reorders: unknown[] = [];
    const created: number[] = [];
    const edited: string[] = [];
    const el = mount(() =>
      h(TChatApp, {
        sidebarStorageKey: 'test-nav-groups',
        autoApplyTheme: false,
        mainNav,
        navLayout: layout,
        ...props,
        onNavLayoutChange: (l: unknown) => changes.push(l),
        onNavReorder: (m: unknown, l: unknown) => reorders.push([m, l]),
        onNavGroupCreate: () => created.push(1),
        onNavGroupEdit: (id: string) => edited.push(id),
      }),
    );
    return { el, changes, reorders, created, edited };
  }

  it('draws the top run, the groups with entries and More, and never the hidden entries', async () => {
    const { el } = mountApp({ navReorderable: true });
    await settle();
    const sidebar = el.querySelector<HTMLElement>('.t-collapsible-sidebar')!;
    expect(order(sidebar)).toEqual(['__primary', 'work', 'home', '__more']);
    expect(toggle(sidebar, 'work').textContent).toContain('Work');
    expect(sidebar.querySelector('[data-nav-item="e"]')).toBeNull();
  });

  it('shows a hidden entry again from the Hidden submenu, as a layout change', async () => {
    const { el, changes } = mountApp({ navReorderable: true });
    await settle();
    contextMenu(row(el.querySelector('.t-collapsible-sidebar')!, 'a'));
    await settle();
    menuButton('[data-nav-hidden]')!.click();
    await settle();
    menuButton('[data-nav-show="e"]')!.click();
    await settle();
    expect(changes).toEqual([
      {
        main: ['a'],
        groups: [
          { id: 'work', label: 'Work', icon: 'lucide:briefcase', items: ['b'] },
          { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: [] },
          { id: 'home', label: 'Home', icon: 'lucide:house', items: ['c'] },
        ],
        more: ['d', 'e'],
        hidden: [],
      },
    ]);
  });

  it('draws the groups without navReorderable too', async () => {
    const { el } = mountApp({ navLayout: { ...layout, hidden: [] } });
    await settle();
    expect(order(el.querySelector('.t-collapsible-sidebar')!)).toEqual(['__primary', 'work', 'home', '__more']);
  });

  it('reports the whole layout when an entry is hidden', async () => {
    const { el, changes, reorders } = mountApp({ navReorderable: true });
    await settle();
    contextMenu(row(el.querySelector('.t-collapsible-sidebar')!, 'a'));
    await settle();
    menuButton('[data-nav-hide]')!.click();
    await settle();
    const expected = {
      main: [],
      groups: [
        { id: 'work', label: 'Work', icon: 'lucide:briefcase', items: ['b'] },
        { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: [] },
        { id: 'home', label: 'Home', icon: 'lucide:house', items: ['c'] },
      ],
      more: ['d'],
      hidden: ['e', 'a'],
    };
    expect(changes).toEqual([expected]);
    expect(reorders).toEqual([[{ itemId: 'a', fromGroupId: '__primary', toGroupId: '__hidden', index: 1 }, expected]]);
  });

  it('moves a group and deletes one, its entries going to More', async () => {
    const { el, changes } = mountApp({ navReorderable: true, navCustomGroups: true });
    await settle();
    const sidebar = el.querySelector<HTMLElement>('.t-collapsible-sidebar')!;
    toggle(sidebar, 'home').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', altKey: true, bubbles: true, cancelable: true }));
    await settle();
    // The empty group keeps its place among the person's groups.
    expect((changes[0] as ChatNavLayout).groups!.map((g) => g.id)).toEqual(['work', 'home', 'empty']);

    contextMenu(toggle(sidebar, 'work'));
    await settle();
    menuButton('[data-nav-group-delete]')!.click();
    await settle();
    expect(changes[1]).toEqual({
      main: ['a'],
      groups: [
        { id: 'empty', label: 'Empty', icon: 'lucide:folder', items: [] },
        { id: 'home', label: 'Home', icon: 'lucide:house', items: ['c'] },
      ],
      more: ['d', 'b'],
      hidden: ['e'],
    });
  });

  it('asks the page for New group and Edit group only with navCustomGroups', async () => {
    const { el, created, edited } = mountApp({ navReorderable: true, navCustomGroups: true });
    await settle();
    const sidebar = el.querySelector<HTMLElement>('.t-collapsible-sidebar')!;
    contextMenu(toggle(sidebar, '__more'));
    await settle();
    menuButton('[data-nav-group-create]')!.click();
    await settle();
    contextMenu(toggle(sidebar, 'home'));
    await settle();
    menuButton('[data-nav-group-edit]')!.click();
    await settle();
    expect(created).toEqual([1]);
    expect(edited).toEqual(['home']);
  });

  it('offers neither without navCustomGroups', async () => {
    const { el } = mountApp({ navReorderable: true });
    await settle();
    contextMenu(toggle(el.querySelector('.t-collapsible-sidebar')!, 'home'));
    await settle();
    expect(menuButton('[data-nav-group-edit]')).toBeNull();
    expect(menuButton('[data-nav-group-create]')).toBeNull();
    expect(menuButton('[data-nav-group-move="up"]')).not.toBeNull();
  });

  it('shows the groups in the rail as it shows More, and leaves the hidden entries out', async () => {
    const { el } = mountApp({ navReorderable: true }, 'icon');
    await settle();
    const rail = el.querySelector<HTMLElement>('.t-chat-rail')!;
    const labels = Array.from(rail.querySelectorAll<HTMLElement>('.t-chat-rail__group--top [aria-label]')).map((b) => b.getAttribute('aria-label'));
    expect(labels).toEqual(expect.arrayContaining(['A', 'B', 'C', 'D']));
    expect(labels).not.toContain('E');
    // A rule before each group: top, work, home, more.
    expect(rail.querySelectorAll('.t-chat-rail__group--top .t-chat-rail__sep')).toHaveLength(3);
  });
});

describe('TNavGroupDialog', () => {
  const icons = ['lucide:folder', 'lucide:briefcase', { value: 'lucide:house', label: 'Home' }];

  it('emits the trimmed name and the chosen icon, and keeps Create off while the name is empty', async () => {
    const drafts: unknown[] = [];
    const open = ref(true);
    mount(() => h(TNavGroupDialog, { modelValue: open.value, 'onUpdate:modelValue': (v: boolean) => (open.value = v), icons, onSubmit: (d: unknown) => drafts.push(d) }));
    await settle();
    const dialog = document.querySelector<HTMLElement>('[data-nav-group-dialog]')!;
    expect(dialog.textContent).toContain('New group');
    const confirm = document.querySelector<HTMLButtonElement>('[data-dialog-confirm]')!;
    expect(confirm.disabled).toBe(true);
    expect(confirm.textContent).toContain('Create');
    const input = document.querySelector<HTMLInputElement>('[data-nav-group-name]')!;
    input.value = '  Research  ';
    input.dispatchEvent(new Event('input'));
    await settle();
    expect(confirm.disabled).toBe(false);
    // The first icon is chosen to start with.
    expect(document.querySelector('[role="radio"][aria-checked="true"]')!.getAttribute('data-value')).toBe('lucide:folder');
    document.querySelector<HTMLButtonElement>('[data-value="lucide:house"]')!.click();
    await settle();
    confirm.click();
    await settle();
    expect(drafts).toEqual([{ label: 'Research', icon: 'lucide:house' }]);
    // Closing is the page's.
    expect(open.value).toBe(true);
  });

  it('starts an edit from the group’s name and icon, with Save', async () => {
    const drafts: unknown[] = [];
    mount(() => h(TNavGroupDialog, { modelValue: true, icons, editing: true, label: 'Work', icon: 'lucide:briefcase', onSubmit: (d: unknown) => drafts.push(d) }));
    await settle();
    expect(document.querySelector('[data-nav-group-dialog]')!.textContent).toContain('Edit group');
    expect(document.querySelector<HTMLInputElement>('[data-nav-group-name]')!.value).toBe('Work');
    const confirm = document.querySelector<HTMLButtonElement>('[data-dialog-confirm]')!;
    expect(confirm.textContent).toContain('Save');
    confirm.click();
    await settle();
    expect(drafts).toEqual([{ label: 'Work', icon: 'lucide:briefcase' }]);
  });
});

describe('TIconPicker', () => {
  it('is a radio group named after each icon, moved through with the arrow keys', async () => {
    const value = ref<string | null>('lucide:folder-open');
    const el = mount(() =>
      h(TIconPicker, { label: 'Icon', icons: ['lucide:folder-open', 'lucide:star', 'lucide:star'], modelValue: value.value, 'onUpdate:modelValue': (v: string) => (value.value = v) }),
    );
    await settle();
    const radios = Array.from(el.querySelectorAll<HTMLElement>('[role="radio"]'));
    expect(radios.map((r) => r.getAttribute('aria-label'))).toEqual(['folder open', 'star']);
    expect(radios.map((r) => r.tabIndex)).toEqual([0, -1]);
    radios[0]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    await settle();
    expect(value.value).toBe('lucide:star');
    radios[1]!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    await settle();
    expect(value.value).toBe('lucide:folder-open');
  });
});
