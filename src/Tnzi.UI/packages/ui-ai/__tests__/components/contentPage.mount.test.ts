/**
 * Content pages (docs/coding-standards/ui-ai-content-page.md): the page shell and its
 * width tiers, the dialog variant and what it does to setting rows, the settings dialog's
 * pane without a heading, the detail page's back button, and the list pieces (card,
 * list rows, table selection and sorting, the footer states, the selection bar).
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Comment, createApp, defineComponent, h, nextTick, ref, type App } from 'vue';

const { default: TContentPage } = await import('../../src/components/layout/TContentPage.vue');
const { default: TSettingRow } = await import('../../src/components/layout/TSettingRow.vue');
const { default: TCard } = await import('../../src/components/layout/TCard.vue');
const { default: TList } = await import('../../src/components/layout/TList.vue');
const { default: TListItem } = await import('../../src/components/layout/TListItem.vue');
const { default: TTable } = await import('../../src/components/layout/TTable.vue');
const { default: TListFooter } = await import('../../src/components/layout/TListFooter.vue');
const { default: TSelectionBar } = await import('../../src/components/layout/TSelectionBar.vue');
const { default: TVirtualList } = await import('../../src/components/layout/TVirtualList.vue');
const { default: TSettingsDialog } = await import('../../src/components/overlay/TSettingsDialog.vue');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(render: () => unknown): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => render }));
  app.mount(host);
  for (let i = 0; i < 3; i += 1) await nextTick();
  return host;
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

describe('TContentPage', () => {
  it.each([
    ['narrow', 'var(--tnzi-ai-page-width-narrow)'],
    ['default', 'var(--tnzi-ai-page-width-default)'],
    ['wide', 'var(--tnzi-ai-page-width-wide)'],
    ['full', 'none'],
  ])('width %s limits the column to %s', async (width, value) => {
    const el = await mount(() => h(TContentPage, { width }, () => h('p', 'body')));
    expect(el.querySelector<HTMLElement>('.t-content-page')!.style.getPropertyValue('--t-content-page-width')).toBe(value);
  });

  it('puts #start on the left and #end on the right of one toolbar row', async () => {
    const el = await mount(() =>
      h(TContentPage, null, { start: () => h('span', { class: 'seg' }), end: () => h('span', { class: 'act' }), default: () => h('p') }),
    );
    expect(el.querySelector('.t-content-page__start .seg')).not.toBeNull();
    expect(el.querySelector('.t-content-page__end .act')).not.toBeNull();
  });

  it.each(['start', 'end', 'toolbar'] as const)('shows the toolbar row once #%s arrives later, and drops it when it goes', async (name) => {
    const loaded = ref(false);
    const el = await mount(() =>
      h(TContentPage, null, {
        default: () => h('p'),
        ...(loaded.value ? { [name]: () => h('span', { class: 'late' }) } : {}),
      }),
    );
    expect(el.querySelector('.t-content-page__toolbar')).toBeNull();
    loaded.value = true;
    await nextTick();
    expect(el.querySelector('.t-content-page__toolbar .late')).not.toBeNull();
    loaded.value = false;
    await nextTick();
    expect(el.querySelector('.t-content-page__toolbar')).toBeNull();
  });

  it('shows #title and #selection once they arrive later', async () => {
    const loaded = ref(false);
    const el = await mount(() =>
      h(TContentPage, null, {
        default: () => h('p'),
        ...(loaded.value ? { title: () => 'Mail', selection: () => h('div', { class: 'bar' }) } : {}),
      }),
    );
    expect(el.querySelector('.t-content-page__title')).toBeNull();
    expect(el.querySelector('.t-content-page__selection')).toBeNull();
    loaded.value = true;
    await nextTick();
    expect(el.querySelector('.t-content-page__title')!.textContent).toBe('Mail');
    expect(el.querySelector('.t-content-page__selection .bar')).not.toBeNull();
  });

  it('counts a slot whose content is switched off inside as empty, and sees it switched on', async () => {
    const accounts = ref<string[]>([]);
    const el = await mount(() =>
      h(TContentPage, null, {
        default: () => h('p'),
        end: () => (accounts.value.length ? [h('button', { class: 'acct' }, accounts.value[0])] : [h(Comment, 'v-if')]),
      }),
    );
    expect(el.querySelector('.t-content-page__toolbar')).toBeNull();
    accounts.value = ['me@example.com'];
    await nextTick();
    expect(el.querySelector('.t-content-page__end .acct')).not.toBeNull();
  });

  it('keeps the back button out of the scrolling left side, ahead of it', async () => {
    const el = await mount(() =>
      h(TContentPage, { backLabel: 'Library', narrow: true }, { start: () => h('span', { class: 'seg' }), end: () => h('button', { class: 'act' }), default: () => h('p') }),
    );
    const toolbar = el.querySelector('.t-content-page__toolbar')!;
    const lead = toolbar.querySelector('.t-content-page__lead')!;
    expect(lead.querySelector('[data-content-page-back]')).not.toBeNull();
    expect(toolbar.querySelector('.t-content-page__start [data-content-page-back]')).toBeNull();
    expect([...toolbar.children].map((c) => c.className.split(' ')[0])).toEqual([
      't-content-page__lead',
      't-content-page__start',
      't-content-page__end',
    ]);
  });

  it('has no toolbar row when nothing goes in it', async () => {
    const el = await mount(() => h(TContentPage, null, () => h('p')));
    expect(el.querySelector('.t-content-page__toolbar')).toBeNull();
  });

  it('starts a detail page with a back button named after the list', async () => {
    const back = vi.fn();
    const el = await mount(() => h(TContentPage, { backLabel: 'Projects', narrow: false, onBack: back }, () => h('p')));
    const button = el.querySelector<HTMLButtonElement>('[data-content-page-back]')!;
    expect(button.textContent?.trim()).toBe('Projects');
    button.click();
    expect(back).toHaveBeenCalled();
  });

  it('in a dialog has no width limit and makes setting rows compact', async () => {
    const el = await mount(() =>
      h(TContentPage, { variant: 'dialog', width: 'narrow' }, () => h(TSettingRow, { label: 'Language' }, () => h('span'))),
    );
    const page = el.querySelector<HTMLElement>('.t-content-page')!;
    expect(page.classList.contains('t-content-page--dialog')).toBe(true);
    expect(page.style.getPropertyValue('--t-content-page-width')).toBe('');
    expect(el.querySelector('.t-setting-row')!.classList.contains('t-setting-row--compact')).toBe(true);
  });

  it('leaves setting rows as they are on a main page', async () => {
    const el = await mount(() => h(TContentPage, null, () => h(TSettingRow, { label: 'Language' }, () => h('span'))));
    expect(el.querySelector('.t-setting-row')!.classList.contains('t-setting-row--compact')).toBe(false);
  });
});

describe('TContentPage sticky head', () => {
  type Callback = (entries: { isIntersecting: boolean }[]) => void;
  let callbacks: Callback[] = [];
  beforeEach(() => {
    callbacks = [];
    vi.stubGlobal(
      'IntersectionObserver',
      class {
        constructor(cb: Callback) {
          callbacks.push(cb);
        }
        observe() {}
        disconnect() {}
      },
    );
  });
  afterEach(() => vi.unstubAllGlobals());

  it('makes the head (title and toolbar) one sticky block, with a marker for what scrolls away', async () => {
    const el = await mount(() => h(TContentPage, { title: 'Projects' }, { end: () => h('button', 'New'), default: () => h('p') }));
    const head = el.querySelector('[data-content-page-head]')!;
    expect(head.classList.contains('is-sticky')).toBe(true);
    expect(head.querySelector('h1')!.textContent).toBe('Projects');
    expect(head.querySelector('.t-content-page__toolbar')).not.toBeNull();
    expect(el.querySelector('.t-content-page')!.classList.contains('t-content-page--titled')).toBe(true);
    expect(el.querySelector('.t-content-page__marker')).not.toBeNull();
  });

  it('shows the hairline only once the head is stuck', async () => {
    const el = await mount(() => h(TContentPage, null, { start: () => h('span'), default: () => h('p') }));
    const head = el.querySelector('[data-content-page-head]')!;
    expect(head.classList.contains('is-stuck')).toBe(false);
    callbacks.at(-1)!([{ isIntersecting: false }]);
    await nextTick();
    expect(head.classList.contains('is-stuck')).toBe(true);
    callbacks.at(-1)!([{ isIntersecting: true }]);
    await nextTick();
    expect(head.classList.contains('is-stuck')).toBe(false);
  });

  it('scrolls away with sticky off, and has no head when there is nothing to put in it', async () => {
    const el = await mount(() => [
      h(TContentPage, { sticky: false, class: 'off' }, { start: () => h('span'), default: () => h('p') }),
      h(TContentPage, { class: 'bare' }, () => h('p')),
    ]);
    expect(el.querySelector('.off [data-content-page-head]')!.classList.contains('is-sticky')).toBe(false);
    expect(el.querySelector('.off .t-content-page__marker')).toBeNull();
    expect(el.querySelector('.bare [data-content-page-head]')).toBeNull();
  });
});

describe('TSettingsDialog pane', () => {
  it('has no heading: the pane is a region named after the open section, and its rows are compact', async () => {
    await mount(() =>
      h(
        TSettingsDialog,
        { modelValue: true, sections: [{ id: 'general', label: 'General', icon: 'lucide:settings' }], activeSection: 'general' },
        { general: () => h(TSettingRow, { label: 'Language' }, () => h('span')) },
      ),
    );
    const pane = document.querySelector('[data-settings-pane]')!;
    expect(pane.getAttribute('aria-label')).toBe('General');
    expect(pane.querySelector('h3')).toBeNull();
    expect(pane.querySelector('.t-setting-row')!.classList.contains('t-setting-row--compact')).toBe(true);
  });
});

describe('TCard', () => {
  it('is a button when clickable, a link with an href, and keeps #extra its own target', async () => {
    const select = vi.fn();
    const extra = vi.fn();
    const el = await mount(() => [
      h(TCard, { title: 'One', clickable: true, onSelect: select }, { extra: () => h('button', { class: 'x', onClick: extra }) }),
      h(TCard, { title: 'Two', href: '/two' }),
    ]);
    const [one, two] = el.querySelectorAll<HTMLElement>('[data-card]');
    // The card's target is its title, a button or a link; the card itself is not one.
    expect(one!.tagName).toBe('DIV');
    const target = one!.querySelector<HTMLElement>('[data-card-target]')!;
    expect(target.tagName).toBe('BUTTON');
    expect(target.textContent).toBe('One');
    expect(two!.querySelector('[data-card-target]')!.tagName).toBe('A');
    expect(two!.querySelector('[data-card-target]')!.getAttribute('href')).toBe('/two');
    // #extra is beside the target, not inside it, and a click there does not select.
    expect(target.contains(one!.querySelector('.x'))).toBe(false);
    one!.querySelector<HTMLButtonElement>('.x')!.click();
    expect(extra).toHaveBeenCalled();
    expect(select).not.toHaveBeenCalled();
    target.click();
    expect(select).toHaveBeenCalledTimes(1);
    // A script clicking the card itself still selects it, once.
    one!.click();
    expect(select).toHaveBeenCalledTimes(2);
  });

  it('describes the target by the description, marks a chosen button card pressed, and has no target when static', async () => {
    const el = await mount(() => [
      h(TCard, { title: 'One', description: 'First', clickable: true, selected: true }),
      h(TCard, { title: 'Two', description: 'Second' }),
    ]);
    const [one, two] = el.querySelectorAll<HTMLElement>('[data-card]');
    const target = one!.querySelector('[data-card-target]')!;
    expect(target.getAttribute('aria-pressed')).toBe('true');
    expect(document.getElementById(target.getAttribute('aria-describedby')!)!.textContent).toBe('First');
    expect(two!.querySelector('[data-card-target]')).toBeNull();
    expect(two!.querySelector('button, a')).toBeNull();
  });

  it('puts #icon in the head tile in place of the icon, cut to the tile', async () => {
    const el = await mount(() => [
      h(TCard, { title: 'App', icon: 'lucide:box' }, { icon: () => h('img', { src: '/app.png', alt: '' }) }),
      h(TCard, { title: 'Plain', icon: 'lucide:box' }),
      h(TCard, { title: 'None' }),
    ]);
    const [app, plain, none] = el.querySelectorAll<HTMLElement>('[data-card]');
    const tile = app!.querySelector('.t-card__icon')!;
    expect(tile.classList.contains('t-card__icon--custom')).toBe(true);
    expect(tile.querySelector('img')!.getAttribute('src')).toBe('/app.png');
    expect(tile.querySelector('svg, .iconify')).toBeNull();
    expect(plain!.querySelector('.t-card__icon')!.classList.contains('t-card__icon--custom')).toBe(false);
    expect(none!.querySelector('.t-card__icon')).toBeNull();
  });
});

describe('TList', () => {
  it('rows select, and a selectable row reports its checkbox', async () => {
    const select = vi.fn();
    const checked = vi.fn();
    const el = await mount(() =>
      h(TList, { size: 'sm' }, () => h(TListItem, { title: 'Inbox', clickable: true, selectable: true, onSelect: select, 'onUpdate:checked': checked })),
    );
    expect(el.querySelector('.t-list-item')!.classList.contains('t-list-item--sm')).toBe(true);
    el.querySelector<HTMLButtonElement>('.t-list-item__main')!.click();
    expect(select).toHaveBeenCalled();
    const box = el.querySelector<HTMLInputElement>('.t-list-item__check input')!;
    box.checked = true;
    box.dispatchEvent(new Event('change'));
    expect(checked).toHaveBeenCalledWith(true);
  });

  it('marks the row itself as a target (its hover fill), only when it is one', async () => {
    const el = await mount(() =>
      h(TList, () => [
        h(TListItem, { title: 'Button', clickable: true }),
        h(TListItem, { title: 'Link', href: '/x' }),
        h(TListItem, { title: 'Plain' }),
      ]),
    );
    const rows = [...el.querySelectorAll('.t-list-item')].map((row) => row.classList.contains('is-interactive'));
    expect(rows).toEqual([true, true, false]);
  });
});

describe('TTable', () => {
  const columns = [
    { key: 'name', label: 'Name', sortable: true },
    { key: 'size', label: 'Size', align: 'right' as const, wide: true },
  ];
  const rows = [
    { id: 'a', name: 'Alpha', size: 3 },
    { id: 'b', name: 'Beta', size: 5 },
  ];

  it('selects all rows from the header and reports the keys', async () => {
    const selected = ref<readonly string[]>([]);
    const el = await mount(() =>
      h(TTable, { columns, rows, selectable: true, selected: selected.value, 'onUpdate:selected': (v: readonly string[]) => (selected.value = v) }),
    );
    const all = el.querySelector<HTMLInputElement>('[data-table-select-all]')!;
    all.checked = true;
    all.dispatchEvent(new Event('change'));
    await nextTick();
    expect(selected.value).toEqual(['a', 'b']);
  });

  it('cycles a sortable column through ascending, descending and none, and marks it', async () => {
    const sort = ref<{ key: string; direction: 'asc' | 'desc' } | null>(null);
    const el = await mount(() => h(TTable, { columns, rows, sort: sort.value, 'onUpdate:sort': (v: typeof sort.value) => (sort.value = v) }));
    const button = el.querySelector<HTMLButtonElement>('[data-table-sort]')!;
    button.click();
    await nextTick();
    expect(sort.value).toEqual({ key: 'name', direction: 'asc' });
    expect(el.querySelector('th')!.getAttribute('aria-sort')).toBe('ascending');
    button.click();
    await nextTick();
    expect(sort.value).toEqual({ key: 'name', direction: 'desc' });
    button.click();
    await nextTick();
    expect(sort.value).toBeNull();
  });

  it('opens a row by click or by Enter on it', async () => {
    const open = vi.fn();
    const el = await mount(() => h(TTable, { columns, rows, clickable: true, onRowClick: open }));
    const row = el.querySelector<HTMLElement>('[data-table-row]')!;
    row.click();
    row.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    expect(open).toHaveBeenCalledTimes(2);
    expect(open).toHaveBeenCalledWith(rows[0]);
  });
});

describe('TListFooter', () => {
  it('says it is loading, offers a retry after a failure, and marks the end after more than one page', async () => {
    const retry = vi.fn();
    const status = ref<'loading' | 'error' | 'done'>('loading');
    const pages = ref(1);
    const el = await mount(() => h(TListFooter, { status: status.value, pages: pages.value, onRetry: retry }));
    expect(el.textContent).toContain(en.list.loadingMore);
    status.value = 'error';
    await nextTick();
    el.querySelector<HTMLButtonElement>('[data-list-retry]')!.click();
    expect(retry).toHaveBeenCalled();
    status.value = 'done';
    await nextTick();
    expect(el.textContent).not.toContain(en.list.end);
    pages.value = 2;
    await nextTick();
    expect(el.textContent).toContain(en.list.end);
  });

  it('offers a Load more button when manual', async () => {
    const more = vi.fn();
    const el = await mount(() => h(TListFooter, { status: 'idle', manual: true, onLoadMore: more }));
    el.querySelector<HTMLButtonElement>('[data-list-load-more]')!.click();
    expect(more).toHaveBeenCalled();
  });
});

describe('TSelectionBar', () => {
  it('shows only while something is selected, with the count and a clear button', async () => {
    const count = ref(0);
    const clear = vi.fn();
    const el = await mount(() => h(TSelectionBar, { count: count.value, onClear: clear }, () => h('button', 'Delete')));
    expect(el.querySelector('[data-selection-bar]')).toBeNull();
    count.value = 3;
    await nextTick();
    expect(el.querySelector('[data-selection-bar]')!.textContent).toContain('3 selected');
    el.querySelector<HTMLButtonElement>('[data-selection-clear]')!.click();
    expect(clear).toHaveBeenCalled();
  });
});

describe('TVirtualList', () => {
  it('draws only the rows in view, placed at their offsets', async () => {
    const items = Array.from({ length: 1000 }, (_, i) => `Row ${i}`);
    const el = await mount(() => h(TVirtualList, { items, itemHeight: 40, height: 400 }, { default: ({ item }: { item: string }) => h('span', item) }));
    const rows = el.querySelectorAll<HTMLElement>('.t-virtual-list__row');
    expect(rows.length).toBeLessThan(40);
    expect(el.querySelector<HTMLElement>('.t-virtual-list__space')!.style.height).toBe('40000px');
    expect(rows[1]!.style.top).toBe('40px');
  });
});
