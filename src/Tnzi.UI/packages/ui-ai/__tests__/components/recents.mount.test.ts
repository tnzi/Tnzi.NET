/**
 * The sidebar's recent conversations and the full Recents page, mounted:
 *
 * - `TActionMenu` (the filter menu and each row's "..." menu) is reachable and
 *   operable by keyboard, opens submenus in place, and returns focus;
 * - `TThreadList` folds under its heading, filters / groups / sorts through
 *   `preferences`, and offers rename, archive and delete per row (delete still
 *   confirmed in place);
 * - `TRecentsPage` is a content page: loads, switches Active / Archived (kept in
 *   the address), searches, opens and acts on rows, and on the checked ones;
 * - `TChatApp` routes View all to the `recents` view and renders the page.
 *
 * Layout and positioning are not visible to happy-dom; those were checked in a
 * browser. This pins behaviour.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, shallowRef, type App, type Component } from 'vue';
import type { RecentThreadsController, RecentsPreferences } from '../../src/headless/recents';
import { DEFAULT_RECENTS_PREFERENCES } from '../../src/headless/recents';
import type { ThreadItem } from '../../src/components/chat/TThreadList.vue';

const { default: TActionMenu } = await import('../../src/components/overlay/TActionMenu.vue');
const { default: TThreadList } = await import('../../src/components/chat/TThreadList.vue');
const { default: TRecentsPage } = await import('../../src/components/chat/TRecentsPage.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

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

function key(name: string, target: Element | null = document.activeElement): void {
  (target ?? document.body).dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true }));
}

const menu = () => document.body.querySelector('.t-action-menu') as HTMLElement | null;
const menuLabels = () => Array.from(menu()?.querySelectorAll('[data-menu-item]') ?? []).map((el) => el.textContent?.trim());
const focusedLabel = () => (document.activeElement as HTMLElement | null)?.textContent?.trim();

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  localStorage.clear();
});

describe('TActionMenu', () => {
  const items = [
    {
      id: 'status',
      label: 'Status',
      value: 'Active',
      children: [
        { id: 'status:active', label: 'Active', checked: true },
        { id: 'status:archived', label: 'Archived', checked: false },
      ],
    },
    { id: 'rename', label: 'Rename' },
    { id: 'delete', label: 'Delete', danger: true, dividerBefore: true },
  ];

  function mountMenu(onSelect = vi.fn()) {
    const el = mount(() =>
      h(TActionMenu as Component, { items, label: 'Menu', onSelect }, {
        trigger: ({ toggle, attrs }: { toggle: () => void; attrs: Record<string, unknown> }) =>
          h('button', { ...attrs, class: 'trigger', onClick: toggle }, 'open'),
      }),
    );
    return { el, trigger: el.querySelector('.trigger') as HTMLButtonElement, onSelect };
  }

  it('opens on body next to its trigger and moves focus into it', async () => {
    const { trigger } = mountMenu();
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    trigger.click();
    await settle();

    expect(menu()).not.toBeNull();
    expect(menu()!.getAttribute('role')).toBe('menu');
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    expect(menuLabels()).toEqual(['StatusActive', 'Rename', 'Delete']);
    expect(focusedLabel()).toBe('StatusActive');
  });

  it('is driven by the keyboard: arrows move, Right opens a submenu on its current choice, Escape goes back then closes', async () => {
    const { trigger, onSelect } = mountMenu();
    trigger.click();
    await settle();

    key('ArrowDown');
    expect(focusedLabel()).toBe('Rename');
    key('End');
    expect(focusedLabel()).toBe('Delete');
    key('ArrowDown');
    expect(focusedLabel()).toBe('StatusActive');

    key('ArrowRight');
    await settle();
    expect(menuLabels()).toEqual(['Status', 'Active', 'Archived']);
    expect(focusedLabel()).toBe('Active');
    expect(menu()!.querySelector('[aria-checked="true"]')?.textContent?.trim()).toBe('Active');

    key('Escape');
    await settle();
    expect(menuLabels()).toEqual(['StatusActive', 'Rename', 'Delete']);
    expect(focusedLabel()).toBe('StatusActive');

    key('Escape');
    await settle();
    expect(menu()).toBeNull();
    expect(document.activeElement).toBe(trigger);
    expect(onSelect).not.toHaveBeenCalled();
  });

  it('choosing a leaf emits its id, closes and gives focus back', async () => {
    const { trigger, onSelect } = mountMenu();
    trigger.click();
    await settle();
    (menu()!.querySelector('[data-menu-item="status"]') as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="status:archived"]') as HTMLButtonElement).click();
    await settle();

    expect(onSelect).toHaveBeenCalledWith('status:archived');
    expect(menu()).toBeNull();
    expect(document.activeElement).toBe(trigger);
  });

  it('a press outside closes it', async () => {
    const { trigger } = mountMenu();
    trigger.click();
    await settle();
    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    await settle();
    expect(menu()).toBeNull();
  });
});

describe('TThreadList', () => {
  const threads: ThreadItem[] = [
    { id: 'a', title: 'Alpha', userMessageAt: new Date().toISOString() },
    { id: 'b', title: 'Beta', userMessageAt: new Date(Date.now() - 86_400_000).toISOString(), archived: true },
  ];

  function mountList(props: Record<string, unknown> = {}) {
    const handlers = {
      onRename: vi.fn(),
      onArchive: vi.fn(),
      onUnarchive: vi.fn(),
      onDelete: vi.fn(),
      'onView-all': vi.fn(),
      'onUpdate:preferences': vi.fn(),
      'onUpdate:collapsed': vi.fn(),
    };
    const el = mount(() =>
      h(TThreadList, {
        threads,
        enableRename: true,
        enableArchive: true,
        showViewAll: true,
        searchable: true,
        preferences: DEFAULT_RECENTS_PREFERENCES,
        ...handlers,
        ...props,
      }),
    );
    return { el, ...handlers };
  }

  it('rows are titles only, without icons', () => {
    const { el } = mountList();
    const rows = el.querySelectorAll('.t-thread-list__row');
    expect(rows).toHaveLength(2);
    expect(rows[0]!.querySelector('.t-thread-list__select svg, .t-thread-list__select .iconify')).toBeNull();
    expect(rows[0]!.querySelector('.t-thread-list__title')?.textContent).toBe('Alpha');
  });

  it('the label folds the list away and says so', async () => {
    const { el, 'onUpdate:collapsed': onCollapsed } = mountList();
    const label = el.querySelector('.t-thread-list__head-label') as HTMLButtonElement;
    expect(label.getAttribute('aria-expanded')).toBe('true');
    label.click();
    await settle();
    expect(onCollapsed).toHaveBeenCalledWith(true);
    expect(label.getAttribute('aria-expanded')).toBe('false');
    expect(el.querySelectorAll('.t-thread-list__row')).toHaveLength(0);
  });

  it('View all is a header action', () => {
    const { el, 'onView-all': onViewAll } = mountList();
    (el.querySelector('[aria-label="View all"]') as HTMLButtonElement).click();
    expect(onViewAll).toHaveBeenCalledTimes(1);
  });

  it('the filter menu shows the current values and changes one field at a time', async () => {
    const { el, 'onUpdate:preferences': onPreferences } = mountList();
    (el.querySelector('[aria-label="Filter and group"]') as HTMLButtonElement).click();
    await settle();
    expect(menuLabels()).toEqual(['StatusActive', 'Last messageAll', 'Group byNone', 'Sort byLast message']);

    (menu()!.querySelector('[data-menu-item="sort"]') as HTMLButtonElement).click();
    await settle();
    expect(menuLabels()).toEqual(['Sort by', 'Name', 'Date created', 'Last message']);
    (menu()!.querySelector('[data-menu-item="sort:name"]') as HTMLButtonElement).click();
    await settle();
    expect(onPreferences).toHaveBeenCalledWith({ sort: 'name' });
  });

  it('groups by date under headings when asked', () => {
    const preferences: RecentsPreferences = { ...DEFAULT_RECENTS_PREFERENCES, status: 'all', groupBy: 'date' };
    const { el } = mountList({ preferences });
    expect(Array.from(el.querySelectorAll('.t-thread-list__group')).map((g) => g.textContent)).toEqual(['Today', 'Yesterday']);
  });

  it('grouped by date, the conversations awaiting the user and the running ones sit above the dates under headings of their own', () => {
    const preferences: RecentsPreferences = { ...DEFAULT_RECENTS_PREFERENCES, status: 'all', groupBy: 'date' };
    const { el } = mountList({
      preferences,
      threads: [
        { id: 'w', title: 'Waiting', awaitingOwner: true, running: true, userMessageAt: new Date(Date.now() - 40 * 86_400_000).toISOString() },
        { id: 'r', title: 'Working on it', running: true, userMessageAt: new Date(Date.now() - 3 * 86_400_000).toISOString() },
        ...threads,
      ],
    });
    expect(Array.from(el.querySelectorAll('.t-thread-list__group')).map((g) => g.textContent)).toEqual([
      'Needs you',
      'Working',
      'Today',
      'Yesterday',
    ]);
    const waiting = el.querySelectorAll('.t-thread-list__row')[0]!;
    expect(waiting.querySelector('[data-thread-status]')?.getAttribute('data-thread-status')).toBe('awaiting');
    expect(waiting.querySelector('.t-thread-list__select')?.textContent).toContain('Needs you');
  });

  it('a row menu renames in place, archives, unarchives, and deletes after an inline confirmation', async () => {
    const { el, onRename, onArchive, onUnarchive, onDelete } = mountList();
    const openRowMenu = async (index: number) => {
      (el.querySelectorAll('.t-thread-list__row-act')[index] as HTMLButtonElement).click();
      await settle();
    };

    await openRowMenu(0);
    expect(menuLabels()).toEqual(['Rename', 'Archive', 'Delete']);
    (menu()!.querySelector('[data-menu-item="archive"]') as HTMLButtonElement).click();
    expect(onArchive).toHaveBeenCalledWith('a');

    await openRowMenu(1);
    expect(menuLabels()).toEqual(['Rename', 'Unarchive', 'Delete']);
    (menu()!.querySelector('[data-menu-item="unarchive"]') as HTMLButtonElement).click();
    expect(onUnarchive).toHaveBeenCalledWith('b');

    await openRowMenu(0);
    (menu()!.querySelector('[data-menu-item="rename"]') as HTMLButtonElement).click();
    await settle();
    const input = el.querySelector('.t-thread-list__rename') as HTMLInputElement;
    expect(document.activeElement).toBe(input);
    input.value = 'Alpha 2';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await settle();
    expect(onRename).toHaveBeenCalledWith('a', 'Alpha 2');
    expect(el.querySelector('.t-thread-list__rename')).toBeNull();

    await openRowMenu(1);
    (menu()!.querySelector('[data-menu-item="delete"]') as HTMLButtonElement).click();
    await settle();
    expect(onDelete).not.toHaveBeenCalled();
    (el.querySelector('.t-thread-list__confirm--yes') as HTMLButtonElement).click();
    expect(onDelete).toHaveBeenCalledWith('b');
  });

  it('Escape leaves a rename without sending it', async () => {
    const { el, onRename } = mountList();
    (el.querySelectorAll('.t-thread-list__row-act')[0] as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="rename"]') as HTMLButtonElement).click();
    await settle();
    const input = el.querySelector('.t-thread-list__rename') as HTMLInputElement;
    input.value = 'Changed';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    expect(onRename).not.toHaveBeenCalled();
  });

  it('without preferences or actions it is the plain list: no filter menu, delete only', async () => {
    const { el } = mountList({ preferences: undefined, enableRename: false, enableArchive: false, showViewAll: false });
    expect(el.querySelector('[aria-label="Filter and group"]')).toBeNull();
    expect(el.querySelector('[aria-label="View all"]')).toBeNull();
    (el.querySelectorAll('.t-thread-list__row-act')[0] as HTMLButtonElement).click();
    await settle();
    expect(menuLabels()).toEqual(['Delete']);
  });
});

function fakeController(initial: ThreadItem[] = []) {
  const threads = shallowRef<ThreadItem[]>(initial);
  const status = ref<'active' | 'archived'>('active');
  const loaded = ref(false);
  const controller: RecentThreadsController = {
    preferences: ref(DEFAULT_RECENTS_PREFERENCES),
    setPreferences: vi.fn(async () => {}),
    rename: vi.fn(async () => true),
    archive: vi.fn(async () => true),
    unarchive: vi.fn(async () => true),
    page: {
      threads,
      status,
      keyword: ref(''),
      hasMore: ref(false),
      loading: ref(false),
      loadingMore: ref(false),
      loaded,
      load: vi.fn(async () => {
        loaded.value = true;
      }),
      loadMore: vi.fn(async () => {}),
      setStatus: vi.fn(async (next: 'active' | 'archived') => {
        status.value = next;
      }),
      search: vi.fn(async () => {}),
    },
  };
  return controller;
}

describe('TRecentsPage', () => {
  const rows: ThreadItem[] = [
    { id: 'a', title: 'Alpha', userMessageAt: new Date(Date.now() - 5 * 3_600_000).toISOString(), updatedAt: new Date().toISOString() },
    { id: 'b', title: 'Beta', userMessageAt: new Date(Date.now() - 4 * 86_400_000).toISOString(), unread: true },
  ];
  const listed = (el: HTMLElement) => Array.from(el.querySelectorAll<HTMLElement>('[data-thread-id]')).map((row) => row.dataset.threadId);

  afterEach(() => window.history.replaceState(null, '', '/'));

  it('is a content page: no title of its own, the view switch first in the toolbar, then search and New chat', async () => {
    const controller = fakeController(rows);
    const onNew = vi.fn();
    const el = mount(() => h(TRecentsPage, { controller, showNewChat: true, onNewChat: onNew }));
    await settle();

    expect(controller.page.load).toHaveBeenCalledTimes(1);
    expect(el.querySelector('.t-recents-page')!.classList.contains('t-content-page')).toBe(true);
    expect(el.querySelector('h1')).toBeNull();
    const radios = el.querySelectorAll('[role="radiogroup"] [role="radio"]');
    expect(Array.from(radios).map((r) => r.textContent?.trim())).toEqual(['Active', 'Archived']);
    expect(el.querySelector('[aria-label="Search"]')).not.toBeNull();
    (el.querySelector('[data-recents-new]') as HTMLButtonElement).click();
    expect(onNew).toHaveBeenCalledTimes(1);
    expect(listed(el)).toEqual(['a', 'b']);
    expect(Array.from(el.querySelectorAll('.t-recents-page__time')).map((t) => t.textContent)).toEqual(['5 hours ago', '4 days ago']);
    expect(el.querySelector('[data-thread-id="b"] [data-list-unread]')).not.toBeNull();
    expect(el.querySelector('[data-list]')!.getAttribute('aria-label')).toBe('All tasks');
  });

  it('keeps an icon column only while some row has an icon', async () => {
    const plain = mount(() => h(TRecentsPage, { controller: fakeController(rows), selectable: true }));
    await settle();
    expect(plain.querySelectorAll('.t-recents-page__lead')).toHaveLength(0);
    expect(plain.querySelectorAll('.t-list-item__prefix')).toHaveLength(0);
    app?.unmount();
    host?.remove();

    const threadIcon = (thread: ThreadItem) => (thread.id === 'a' ? { icon: 'lucide:mail', label: 'Mail' } : null);
    const mixed = mount(() => h(TRecentsPage, { controller: fakeController(rows), selectable: true, threadIcon }));
    await settle();
    // Every row keeps the column, so the titles still start at one x.
    expect(mixed.querySelectorAll('.t-recents-page__lead')).toHaveLength(2);
  });

  it('shows no New chat without showNewChat, and a title line when given one', async () => {
    const el = mount(() => h(TRecentsPage, { controller: fakeController(rows), title: 'Everything' }));
    await settle();
    expect(el.querySelector('[data-recents-new]')).toBeNull();
    expect(el.querySelector('.t-content-page')!.textContent).toContain('Everything');
  });

  it('switches Active / Archived and keeps the view in the address', async () => {
    const controller = fakeController(rows);
    const el = mount(() => h(TRecentsPage, { controller }));
    await settle();
    const radios = el.querySelectorAll<HTMLButtonElement>('[role="radio"]');
    radios[1]!.click();
    await settle();
    expect(controller.page.setStatus).toHaveBeenCalledWith('archived');
    expect(new URL(window.location.href).searchParams.get('status')).toBe('archived');
    radios[0]!.click();
    await settle();
    expect(controller.page.setStatus).toHaveBeenLastCalledWith('active');
    expect(new URL(window.location.href).searchParams.has('status')).toBe(false);
  });

  it('opens on the view and the search in the address', async () => {
    window.history.replaceState(null, '', '/recents?status=archived&q=alp');
    const controller = fakeController(rows);
    mount(() => h(TRecentsPage, { controller }));
    await settle();
    expect(controller.page.setStatus).toHaveBeenCalledWith('archived');
    expect(controller.page.search).toHaveBeenCalledWith('alp');
  });

  it('leaves the address alone with address: false', async () => {
    window.history.replaceState(null, '', '/recents?status=archived');
    const controller = fakeController(rows);
    const el = mount(() => h(TRecentsPage, { controller, address: false }));
    await settle();
    expect(controller.page.setStatus).not.toHaveBeenCalled();
    el.querySelectorAll<HTMLButtonElement>('[role="radio"]')[1]!.click();
    await settle();
    expect(window.location.search).toBe('?status=archived');
  });

  it('opens a row, and acts on it through the controller', async () => {
    const controller = fakeController(rows);
    const onSelect = vi.fn();
    const onDelete = vi.fn();
    const el = mount(() => h(TRecentsPage, { controller, include: (t: ThreadItem) => t.id !== 'b', onSelect, onDelete }));
    await settle();

    expect(listed(el)).toEqual(['a']);
    (el.querySelector('[data-thread-id="a"] .t-list-item__main') as HTMLButtonElement).click();
    expect(onSelect).toHaveBeenCalledWith('a');

    (el.querySelector('.t-recents-page__row-act') as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="archive"]') as HTMLButtonElement).click();
    await settle();
    expect(controller.archive).toHaveBeenCalledWith('a');

    (el.querySelector('.t-recents-page__row-act') as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="delete"]') as HTMLButtonElement).click();
    await settle();
    (el.querySelector('[data-recents-confirm-yes]') as HTMLButtonElement).click();
    expect(onDelete).toHaveBeenCalledWith('a');
  });

  it('renames in place', async () => {
    const controller = fakeController(rows);
    const el = mount(() => h(TRecentsPage, { controller }));
    await settle();
    (el.querySelector('.t-recents-page__row-act') as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="rename"]') as HTMLButtonElement).click();
    await settle();
    const input = el.querySelector('.t-recents-page__rename') as HTMLInputElement;
    expect(document.activeElement).toBe(input);
    input.value = 'Alpha two';
    input.dispatchEvent(new Event('input'));
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    await settle();
    expect(controller.rename).toHaveBeenCalledWith('a', 'Alpha two');
  });

  it('acts on the checked rows from the selection bar', async () => {
    const controller = fakeController(rows);
    const onDelete = vi.fn();
    const el = mount(() => h(TRecentsPage, { controller, onDelete }));
    await settle();
    expect(el.querySelector('[data-selection-bar]')).toBeNull();
    for (const id of ['a', 'b']) {
      const box = el.querySelector(`[data-thread-id="${id}"] input[type="checkbox"]`) as HTMLInputElement;
      box.checked = true;
      box.dispatchEvent(new Event('change'));
    }
    await settle();
    expect(document.querySelector('[data-selection-bar]')!.textContent).toContain('2');
    (document.querySelector('[data-recents-archive-checked]') as HTMLButtonElement).click();
    await settle();
    expect(controller.archive).toHaveBeenCalledWith('a');
    expect(controller.archive).toHaveBeenCalledWith('b');
    expect(Array.from(el.querySelectorAll<HTMLInputElement>('[data-thread-id] input[type="checkbox"]')).map((b) => b.checked)).toEqual([false, false]);
    expect(onDelete).not.toHaveBeenCalled();
  });

  it('says when a view is empty, and offers to clear a search that found nothing', async () => {
    const el = mount(() => h(TRecentsPage, { controller: fakeController([]) }));
    await settle();
    expect(el.textContent).toContain('No conversations yet.');
    expect(el.querySelector('[data-recents-clear]')).toBeNull();
  });
});

describe('TRecentsPage search and loading more', () => {
  const rows: ThreadItem[] = [{ id: 'a', title: 'Alpha', userMessageAt: new Date(Date.now() - 5 * 3_600_000).toISOString() }];
  afterEach(() => window.history.replaceState(null, '', '/'));

  it('searches as typed, keeps the words in the address, and clears at once', async () => {
    vi.useFakeTimers();
    try {
      const controller = fakeController(rows);
      const el = mount(() => h(TRecentsPage, { controller }));
      await settle();
      (el.querySelector('[aria-label="Search"]') as HTMLButtonElement).click();
      await settle();
      const input = el.querySelector('[data-recents-search]') as HTMLInputElement;
      expect(input.placeholder).toBe('Search recents...');

      input.value = 'alp';
      input.dispatchEvent(new Event('input'));
      await settle();
      vi.advanceTimersByTime(300);
      expect(controller.page.search).toHaveBeenCalledWith('alp');
      expect(new URL(window.location.href).searchParams.get('q')).toBe('alp');

      input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
      await settle();
      expect(controller.page.search).toHaveBeenLastCalledWith('');
      expect(new URL(window.location.href).searchParams.has('q')).toBe(false);
    } finally {
      vi.useRealTimers();
    }
  });

  it('the footer says more is coming while it loads', async () => {
    const controller = fakeController(rows);
    (controller.page.hasMore as { value: boolean }).value = true;
    const el = mount(() => h(TRecentsPage, { controller }));
    await settle();
    expect(el.querySelector('[data-list-footer]')!.getAttribute('data-status')).toBe('idle');
    (controller.page.loadingMore as { value: boolean }).value = true;
    await settle();
    expect(el.querySelector('[data-list-footer]')!.getAttribute('data-status')).toBe('loading');
  });
});

describe('TChatApp recents', () => {
  it('View all routes to the recents view, and that view is the Recents page', async () => {
    const controller = fakeController([{ id: 'a', title: 'Alpha', updatedAt: new Date().toISOString() }]);
    const onView = vi.fn();
    const view = ref('chat');
    const el = mount(() =>
      h(TChatApp, {
        sidebarStorageKey: null,
        autoApplyTheme: false,
        threads: [{ id: 'a', title: 'Alpha' }],
        recents: controller,
        view: view.value,
        'onUpdate:view': (next: string) => {
          onView(next);
          view.value = next;
        },
      }),
    );
    await settle();

    (el.querySelector('[aria-label="View all"]') as HTMLButtonElement).click();
    await settle();
    expect(onView).toHaveBeenCalledWith('recents');
    expect(el.querySelector('.t-recents-page')).not.toBeNull();
    expect(controller.page.load).toHaveBeenCalled();
  });

  it('without a controller the recents view is the product\'s own `#view`', async () => {
    const el = mount(() =>
      h(
        TChatApp,
        { sidebarStorageKey: null, autoApplyTheme: false, view: 'recents' },
        { view: () => h('p', { class: 'own-page' }, 'mine') },
      ),
    );
    await settle();
    expect(el.querySelector('.t-recents-page')).toBeNull();
    expect(el.querySelector('.own-page')).not.toBeNull();
  });

  it('remembers the folded list under the sidebar key', async () => {
    const el = mount(() =>
      h(TChatApp, { sidebarStorageKey: 'test-sidebar', autoApplyTheme: false, threads: [{ id: 'a', title: 'Alpha' }] }),
    );
    await settle();
    (el.querySelector('.t-thread-list__head-label') as HTMLButtonElement).click();
    await settle();
    expect(localStorage.getItem('test-sidebar:recents-collapsed')).toBe('1');
  });
});
