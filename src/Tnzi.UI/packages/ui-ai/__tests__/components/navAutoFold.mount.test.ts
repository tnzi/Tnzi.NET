/**
 * TChatApp folding the top run's last entries into More while the sidebar is
 * short (`navAutoFoldRecentRows`).
 *
 * happy-dom lays nothing out, so the sizes are given here: the pinned nav's
 * rows are 30px high with a 1px gap (a 31px pitch), the recents heading is
 * 28px, and the list's scroller is as high as `room`. The ResizeObserver is a
 * stand-in whose callbacks the tests run.
 */
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';
import type { ChatNavLayout } from '../../src/headless/nav-layout';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

const PITCH = 31;
const NEED = 28 + 3 * PITCH;

let app: App | null = null;
let host: HTMLElement | null = null;
let room = 1000;
let headTop = 0;
const observers: Array<() => void> = [];
const realRect = Element.prototype.getBoundingClientRect;
const realClientHeight = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'clientHeight');
const realResizeObserver = globalThis.ResizeObserver;

function box(top: number, height: number): DOMRect {
  return { top, bottom: top + height, left: 0, right: 240, x: 0, y: top, width: 240, height, toJSON: () => ({}) } as DOMRect;
}

class StubResizeObserver {
  private readonly run: () => void;
  constructor(callback: ResizeObserverCallback) {
    this.run = () => callback([], this as unknown as ResizeObserver);
  }
  observe(): void {
    observers.push(this.run);
  }
  unobserve(): void {}
  disconnect(): void {}
}

beforeEach(() => {
  localStorage.clear();
  room = 1000;
  headTop = 0;
  observers.length = 0;
  Object.defineProperty(window, 'innerWidth', { configurable: true, value: 1280 });
  globalThis.ResizeObserver = StubResizeObserver as unknown as typeof ResizeObserver;
  Object.defineProperty(HTMLElement.prototype, 'clientHeight', {
    configurable: true,
    get(this: HTMLElement) {
      return this.classList.contains('t-collapsible-sidebar__content') ? room : 0;
    },
  });
  Element.prototype.getBoundingClientRect = function (this: Element): DOMRect {
    // The heading at the top of the scroller (jsdom puts the scroller at 0), plus `headTop` above it.
    if (this.classList.contains('t-sidebar-section__head')) return box(headTop, 28);
    const rows = Array.from(document.querySelectorAll('.t-collapsible-sidebar__nav [data-nav-item]'));
    const index = rows.indexOf(this);
    if (index >= 0) return box(index * PITCH, PITCH - 1);
    return realRect.call(this);
  };
});
afterEach(() => {
  Element.prototype.getBoundingClientRect = realRect;
  if (realClientHeight) Object.defineProperty(HTMLElement.prototype, 'clientHeight', realClientHeight);
  globalThis.ResizeObserver = realResizeObserver;
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

async function resize(height: number): Promise<void> {
  room = height;
  for (const run of observers) run();
  await settle();
}

const mainNav = ['a', 'b', 'c', 'd', 'e', 'f'].map((id) => ({ id, label: id.toUpperCase(), icon: 'lucide:folder' }));

function mountApp(props: Record<string, unknown> = {}, slots: Record<string, () => unknown> = {}) {
  localStorage.setItem('test-auto-fold', 'expanded');
  const changes: unknown[] = [];
  const reorders: unknown[] = [];
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(
    defineComponent({
      setup: () => () =>
        h(
          TChatApp,
          {
            sidebarStorageKey: 'test-auto-fold',
            autoApplyTheme: false,
            mainNav,
            ...props,
            onNavLayoutChange: (l: unknown) => changes.push(l),
            onNavReorder: (m: unknown, l: unknown) => reorders.push([m, l]),
          },
          slots,
        ),
    }),
  );
  app.mount(host);
  const sidebar = () => host!.querySelector<HTMLElement>('.t-collapsible-sidebar__nav')!;
  const items = (groupId: string) =>
    Array.from(sidebar().querySelectorAll<HTMLElement>(`[data-nav-group="${groupId}"] [data-nav-item]`)).map((n) => n.dataset.navItem)
      .filter((id) => id !== '__new-chat');
  return { changes, reorders, sidebar, items };
}

describe('TChatApp navAutoFoldRecentRows', () => {
  it('folds the last entries into More, first of its entries, when the list is short', async () => {
    room = NEED - PITCH; // folding 2 gives one row back (the first only makes the More row)
    const { items, changes, reorders } = mountApp();
    await settle();
    expect(items('__primary')).toEqual(['a', 'b', 'c', 'd']);
    expect(items('__more')).toEqual(['e', 'f']);
    expect(changes).toEqual([]);
    expect(reorders).toEqual([]);
  });

  it('folds nothing while the list has its room', async () => {
    room = NEED;
    const { items } = mountApp();
    await settle();
    expect(items('__primary')).toEqual(['a', 'b', 'c', 'd', 'e', 'f']);
    expect(items('__more')).toEqual([]);
  });

  it('counts the space above the heading as part of what the list needs', async () => {
    room = NEED; // enough for the heading and its rows, not for 4px more above the heading
    headTop = 4;
    const { items } = mountApp();
    await settle();
    expect(items('__more')).toEqual(['e', 'f']);
  });

  it('gives the entries back in order as the sidebar grows, and folds them again as it shrinks', async () => {
    room = NEED - 2 * PITCH;
    const { items } = mountApp();
    await settle();
    expect(items('__more')).toEqual(['d', 'e', 'f']);
    // Drawn with three folded, the list has two pitches more than it would unfolded.
    await resize(NEED + PITCH);
    expect(items('__primary')).toEqual(['a', 'b', 'c', 'd']);
    expect(items('__more')).toEqual(['e', 'f']);
    // A lone entry is never folded into a More row of its own: both come back.
    await resize(NEED + 2 * PITCH);
    expect(items('__primary')).toEqual(['a', 'b', 'c', 'd', 'e', 'f']);
    expect(items('__more')).toEqual([]);
    await resize(NEED - PITCH);
    expect(items('__more')).toEqual(['e', 'f']);
  });

  it('folds into the entries More already holds, a row each, when More is drawn anyway', async () => {
    room = NEED - 1;
    const { items } = mountApp({ navLayout: { main: ['a', 'b', 'c', 'd', 'e'], more: ['f'] } });
    await settle();
    expect(items('__primary')).toEqual(['a', 'b', 'c', 'd']);
    expect(items('__more')).toEqual(['e', 'f']);
  });

  it('is off at 0 and off by default when the page draws its own list', async () => {
    room = 10;
    const off = mountApp({ navAutoFoldRecentRows: 0 });
    await settle();
    expect(off.items('__more')).toEqual([]);
    app!.unmount();
    host!.remove();

    const own = mountApp({}, { 'sidebar-content': () => h('div', 'my list') });
    await settle();
    expect(own.items('__more')).toEqual([]);
  });

  it('holds the count still while More is open', async () => {
    room = NEED - PITCH;
    const { items, sidebar } = mountApp();
    await settle();
    sidebar().querySelector<HTMLElement>('[data-nav-group="__more"] [data-nav-toggle]')!.click();
    await settle();
    await resize(10);
    expect(items('__more')).toEqual(['e', 'f']);
  });

  it('stores the unfolded layout, with a moved auto-folded entry where it was put', async () => {
    room = NEED - PITCH;
    const { sidebar, changes } = mountApp({ navReorderable: true });
    await settle();
    // navReorderable draws More anyway, so one entry folds.
    sidebar().querySelector<HTMLElement>('[data-nav-item="f"]')!.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 150 }));
    await settle();
    document.querySelector<HTMLButtonElement>('[data-nav-hide]')!.click();
    await settle();
    expect((changes[0] as ChatNavLayout).main).toEqual(['a', 'b', 'c', 'd', 'e']);
    expect((changes[0] as ChatNavLayout).hidden).toEqual(['f']);
  });

  it('stores the folded entries back in the top run when another entry moves', async () => {
    room = NEED - 2 * PITCH;
    const { sidebar, changes, items } = mountApp({ navReorderable: true });
    await settle();
    expect(items('__more')).toEqual(['e', 'f']);
    sidebar().querySelector<HTMLElement>('[data-nav-item="a"]')!.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: 40, clientY: 150 }));
    await settle();
    document.querySelector<HTMLButtonElement>('[data-nav-hide]')!.click();
    await settle();
    expect((changes[0] as ChatNavLayout).main).toEqual(['b', 'c', 'd', 'e', 'f']);
    expect((changes[0] as ChatNavLayout).more).toEqual([]);
  });
});
