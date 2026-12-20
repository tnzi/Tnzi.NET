/**
 * `TSidebarSection`: the heading of a sidebar list that `TThreadList` is built
 * on and a page's own list reuses. Folding (remembered per key, or held by the
 * page), the actions (View all, Search, Filter with the page's items, the page's
 * own buttons, New) and the list slot.
 */
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import type { ActionMenuItem } from '../../src/components/overlay/TActionMenu.vue';
import { DEFAULT_RECENTS_PREFERENCES, type RecentsPreferences } from '../../src/headless/recents';

const { default: TSidebarSection } = await import('../../src/components/layout/TSidebarSection.vue');
const { default: TThreadList } = await import('../../src/components/chat/TThreadList.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(render: () => ReturnType<typeof h>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => render }));
  app.mount(host);
  return host;
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  localStorage.clear();
  document.body.innerHTML = '';
  vi.useRealTimers();
});

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const label = (el: HTMLElement) => el.querySelector<HTMLButtonElement>('.t-sidebar-section__label')!;
const action = (el: HTMLElement, id: string) => el.querySelector<HTMLButtonElement>(`[data-section-action="${id}"]`);
const rows = (el: HTMLElement) => el.querySelectorAll('.row').length;
const menu = () => document.body.querySelector('.t-action-menu') as HTMLElement | null;

const FILTERS: ActionMenuItem[] = [
  { id: 'state', label: 'State', children: [{ id: 'state:open', label: 'Open', checked: true }, { id: 'state:closed', label: 'Closed' }] },
  { id: 'sort:name', label: 'By name' },
];

function section(props: Record<string, unknown> = {}): HTMLElement {
  return mount(() =>
    h(TSidebarSection, { label: 'Sessions', ...props }, {
      default: () => [h('div', { class: 'row' }, 'One'), h('div', { class: 'row' }, 'Two')],
      after: () => h('div', { class: 'after' }, 'after'),
    }),
  );
}

describe('TSidebarSection folding', () => {
  it('folds the list away from its heading and remembers it under its key', async () => {
    const onCollapsed = vi.fn();
    const el = section({ storageKey: 'app:sessions', 'onUpdate:collapsed': onCollapsed });
    await settle();
    expect(label(el).getAttribute('aria-expanded')).toBe('true');
    expect(rows(el)).toBe(2);

    label(el).click();
    await settle();
    expect(label(el).getAttribute('aria-expanded')).toBe('false');
    expect(rows(el)).toBe(0);
    // `#after` stays below a folded list.
    expect(el.querySelector('.after')).not.toBeNull();
    expect(onCollapsed).toHaveBeenCalledWith(true);
    expect(localStorage.getItem('app:sessions')).toBe('1');

    // A page loaded later starts folded, and unfolding is remembered too.
    app!.unmount();
    host!.remove();
    const again = section({ storageKey: 'app:sessions', defaultCollapsed: false });
    await settle();
    expect(rows(again)).toBe(0);
    label(again).click();
    await settle();
    expect(localStorage.getItem('app:sessions')).toBe('0');
  });

  it('keeps one key per list: another list is not folded with it', async () => {
    localStorage.setItem('app:sessions', '1');
    const el = section({ storageKey: 'app:jobs' });
    await settle();
    expect(rows(el)).toBe(2);
  });

  it('starts folded with defaultCollapsed when nothing is remembered', async () => {
    const el = section({ defaultCollapsed: true });
    await settle();
    expect(rows(el)).toBe(0);
    expect(el.querySelector('.t-sidebar-section__chevron')!.classList.contains('is-collapsed')).toBe(true);
  });

  it('follows the page with v-model:collapsed', async () => {
    const collapsed = ref(true);
    const el = mount(() =>
      h(TSidebarSection, { label: 'Sessions', collapsed: collapsed.value, 'onUpdate:collapsed': (v: boolean) => { collapsed.value = v; } }, () => h('div', { class: 'row' })),
    );
    await settle();
    expect(rows(el)).toBe(0);
    label(el).click();
    await settle();
    expect(collapsed.value).toBe(false);
    expect(rows(el)).toBe(1);
  });

  it('is a plain heading without collapsible', async () => {
    const el = section({ collapsible: false });
    await settle();
    expect(el.querySelector('button.t-sidebar-section__label')).toBeNull();
    expect(el.querySelector('.t-sidebar-section__label')!.textContent).toBe('Sessions');
  });
});

describe('TSidebarSection actions', () => {
  it('shows only the actions asked for, in a fixed order', async () => {
    expect(Array.from(section().querySelectorAll('[data-section-action]'))).toHaveLength(0);
    app!.unmount();
    const el = section({
      showViewAll: true,
      searchable: true,
      filterItems: FILTERS,
      actions: [{ id: 'refresh', icon: 'lucide:refresh-cw', label: 'Refresh' }],
      showAddButton: true,
      addLabel: 'New session',
    });
    await settle();
    const ids = Array.from(el.querySelectorAll<HTMLElement>('[data-section-action]')).map((b) => b.dataset.sectionAction);
    expect(ids).toEqual(['view-all', 'search', 'filter', 'refresh', 'add']);
    expect(action(el, 'filter')!.getAttribute('aria-label')).toBe('Filter and group');
    expect(action(el, 'add')!.getAttribute('aria-label')).toBe('New session');
    // The tooltip is the framework's, not the browser's.
    expect(el.querySelector('[data-section-action][title]')).toBeNull();
  });

  it("opens the filter menu with the page's items and reports the chosen one", async () => {
    const onFilter = vi.fn();
    const el = section({ filterItems: FILTERS, filterLabel: 'Filter sessions', 'onFilterSelect': onFilter });
    await settle();
    action(el, 'filter')!.click();
    await settle();
    expect(menu()!.getAttribute('aria-label')).toBe('Filter sessions');
    (menu()!.querySelector('[data-menu-item="state"]') as HTMLButtonElement).click();
    await settle();
    (menu()!.querySelector('[data-menu-item="state:closed"]') as HTMLButtonElement).click();
    await settle();
    expect(onFilter).toHaveBeenCalledWith('state:closed');
    expect(menu()).toBeNull();
  });

  it('shows the filter as applied with filterActive: engaged, a dot, in view at rest, and said in its name', async () => {
    const filtered = ref(true);
    const el = mount(() =>
      h(TSidebarSection, { label: 'Sessions', filterItems: FILTERS, filterActive: filtered.value }, () => h('div', { class: 'row' })),
    );
    await settle();
    const button = action(el, 'filter')!;
    expect(button.classList.contains('is-on')).toBe(true);
    expect(button.classList.contains('is-applied')).toBe(true);
    expect(button.hasAttribute('data-filter-active')).toBe(true);
    expect(button.querySelector('.t-sidebar-section__dot')).not.toBeNull();
    expect(button.getAttribute('aria-label')).toBe('Filter and group, Filters applied');

    filtered.value = false;
    await settle();
    expect(button.classList.contains('is-on')).toBe(false);
    expect(button.classList.contains('is-applied')).toBe(false);
    expect(button.querySelector('.t-sidebar-section__dot')).toBeNull();
    expect(button.getAttribute('aria-label')).toBe('Filter and group');
  });

  it('keeps an applied filter in view while the other actions wait for hover', () => {
    const css = readFileSync(resolve(dirname(fileURLToPath(import.meta.url)), '../../src/components/layout/TSidebarSection.vue'), 'utf8');
    expect(css).toMatch(/\.t-sidebar-section__act\.is-applied\s*\{\s*opacity:\s*1/);
  });

  it('emits view-all, add and the page actions', async () => {
    const onViewAll = vi.fn();
    const onAdd = vi.fn();
    const onAction = vi.fn();
    const el = section({
      showViewAll: true,
      showAddButton: true,
      actions: [{ id: 'refresh', icon: 'lucide:refresh-cw', label: 'Refresh', pressed: true }],
      onViewAll,
      onAdd,
      onAction,
    });
    await settle();
    action(el, 'view-all')!.click();
    action(el, 'add')!.click();
    action(el, 'refresh')!.click();
    expect(onViewAll).toHaveBeenCalledTimes(1);
    expect(onAdd).toHaveBeenCalledTimes(1);
    expect(onAction).toHaveBeenCalledWith('refresh');
    expect(action(el, 'refresh')!.getAttribute('aria-pressed')).toBe('true');
  });

  it('search opens a field (unfolding the list), reports what is typed, and Escape clears and closes it', async () => {
    vi.useFakeTimers();
    const onSearch = vi.fn();
    const onToggle = vi.fn();
    const el = section({ searchable: true, defaultCollapsed: true, onSearch, onSearchToggle: onToggle, searchPlaceholder: 'Search sessions' });
    await settle();
    action(el, 'search')!.click();
    await settle();
    expect(rows(el)).toBe(2);
    const input = el.querySelector<HTMLInputElement>('.t-sidebar-section__search-input')!;
    expect(input.placeholder).toBe('Search sessions');
    expect(document.activeElement).toBe(input);
    expect(onToggle).toHaveBeenCalledWith(true);

    input.value = ' deploy ';
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(400);
    expect(onSearch).toHaveBeenLastCalledWith('deploy');

    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await settle();
    expect(onSearch).toHaveBeenLastCalledWith('');
    expect(el.querySelector('.t-sidebar-section__search-input')).toBeNull();
    expect(onToggle).toHaveBeenLastCalledWith(false);
  });
});

describe('TThreadList on TSidebarSection', () => {
  it('draws its heading with the section, and remembers its fold under collapseStorageKey', async () => {
    const el = mount(() =>
      h(TThreadList, {
        threads: [{ id: 'a', title: 'Alpha' }],
        label: 'Recents',
        collapseStorageKey: 'chat:recents-collapsed',
        searchable: true,
        showViewAll: true,
      }),
    );
    await settle();
    expect(el.querySelector('.t-thread-list.t-sidebar-section')).not.toBeNull();
    expect(Array.from(el.querySelectorAll<HTMLElement>('[data-section-action]')).map((b) => b.dataset.sectionAction)).toEqual(['view-all', 'search']);
    label(el).click();
    await settle();
    expect(el.querySelector('.t-thread-list__row')).toBeNull();
    expect(localStorage.getItem('chat:recents-collapsed')).toBe('1');
  });

  it('shows its filter as applied while the recents preferences differ from the defaults', async () => {
    const preferences = ref<RecentsPreferences>(DEFAULT_RECENTS_PREFERENCES);
    const el = mount(() => h(TThreadList, { threads: [], label: 'Recents', preferences: preferences.value }));
    await settle();
    expect(action(el, 'filter')!.hasAttribute('data-filter-active')).toBe(false);
    for (const patch of [{ status: 'archived' }, { lastActivity: '3d' }, { groupBy: 'date' }, { sort: 'created' }] as const) {
      preferences.value = { ...DEFAULT_RECENTS_PREFERENCES, ...patch };
      await settle();
      expect(action(el, 'filter')!.hasAttribute('data-filter-active')).toBe(true);
    }
    preferences.value = DEFAULT_RECENTS_PREFERENCES;
    await settle();
    expect(action(el, 'filter')!.hasAttribute('data-filter-active')).toBe(false);
  });
});
