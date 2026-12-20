/**
 * `TMenuSubmenu` in a `TContextMenu`: the account menu's submenu for a menu
 * written as entries. With a mouse it flies out beside the menu on hover (or a
 * click); on a touch screen it opens in the menu's place under a back row.
 * Right / Enter open it and focus into it, Left / Escape close it and focus
 * its entry, and Up / Down stay within the level that has focus.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';
import { SUBMENU_CLOSE_DELAY_MS, SUBMENU_OPEN_DELAY_MS } from '../../src/headless/submenu-intent';

const { default: TContextMenu } = await import('../../src/components/overlay/TContextMenu.vue');
const { default: TMenuItem } = await import('../../src/components/overlay/TMenuItem.vue');
const { default: TMenuSubmenu } = await import('../../src/components/overlay/TMenuSubmenu.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

function stubPointer(kind: 'fine' | 'touch'): void {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: kind === 'fine' ? query.includes('hover: hover') : query.includes('hover: none'),
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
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

function mountMenu(chosen: string[]) {
  const menu = ref<InstanceType<typeof TContextMenu> | null>(null);
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(
    defineComponent({
      setup: () => () =>
        h(TContextMenu, { ref: menu, label: 'File' }, {
          default: ({ close }: { close: () => void }) => [
            h(TMenuItem, { 'data-test': 'rename', onClick: () => (chosen.push('rename'), close()) }, () => 'Rename'),
            h(TMenuSubmenu, { id: 'move', label: 'Move to', icon: 'lucide:folder-input', 'data-test': 'move' }, () => [
              h(TMenuItem, { 'data-test': 'a', checked: true, disabled: true }, () => 'Here'),
              h(TMenuItem, { 'data-test': 'b', onClick: () => (chosen.push('b'), close()) }, () => 'Archive'),
              h(TMenuItem, { 'data-test': 'c', onClick: () => (chosen.push('c'), close()) }, () => 'Trash'),
            ]),
            h(TMenuItem, { 'data-test': 'delete', danger: true }, () => 'Delete'),
          ],
        }),
    }),
  );
  app.mount(host);
  return { open: async () => (menu.value!.openAt({ x: 40, y: 40 }), await settle()) };
}

const q = (test: string) => document.querySelector<HTMLButtonElement>(`[data-test="${test}"]`);
const panel = () => document.querySelector<HTMLElement>('[data-menu-submenu-panel="move"]');
const pointer = (type: string, target: EventTarget, x = 50, y = 50) =>
  target.dispatchEvent(new PointerEvent(type, { bubbles: type !== 'pointerenter' && type !== 'pointerleave', pointerType: 'mouse', clientX: x, clientY: y }));

describe('TMenuSubmenu with a mouse', () => {
  it('flies out beside the menu when the pointer rests on its entry, and closes on another row', async () => {
    stubPointer('fine');
    vi.useFakeTimers();
    const chosen: string[] = [];
    const menu = mountMenu(chosen);
    await menu.open();
    const trigger = q('move')!;
    expect(trigger.getAttribute('data-menu-submenu-trigger')).toBe('move');
    expect(trigger.getAttribute('aria-haspopup')).toBe('menu');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(panel()).toBeNull();

    const menuEl = document.querySelector<HTMLElement>('[data-context-menu]')!;
    pointer('pointerenter', menuEl);
    pointer('pointerenter', trigger);
    vi.advanceTimersByTime(SUBMENU_OPEN_DELAY_MS + 10);
    await settle();
    expect(panel()).not.toBeNull();
    expect(panel()!.classList.contains('t-menu-submenu__flyout')).toBe(true);
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    expect(trigger.getAttribute('aria-controls')).toBe(panel()!.id);
    // The menu stays as it is: its other entries are still there.
    expect(q('rename')).not.toBeNull();

    // Resting on a row without a submenu closes it.
    pointer('pointerleave', trigger, 50, 200);
    pointer('pointerover', q('delete')!);
    vi.advanceTimersByTime(SUBMENU_CLOSE_DELAY_MS + SUBMENU_OPEN_DELAY_MS + 500);
    await settle();
    expect(panel()).toBeNull();
  });

  it('opens on a click too, and a choice in it closes the whole menu', async () => {
    stubPointer('fine');
    const chosen: string[] = [];
    const menu = mountMenu(chosen);
    await menu.open();
    q('move')!.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 1 }));
    await settle();
    expect(panel()).not.toBeNull();
    q('b')!.click();
    await settle();
    expect(chosen).toEqual(['b']);
    expect(document.querySelector('[data-context-menu]')).toBeNull();
  });

  it('moves within the open level with the keys and comes back out with Left and Escape', async () => {
    stubPointer('fine');
    const menu = mountMenu([]);
    await menu.open();
    const trigger = q('move')!;
    trigger.focus();
    trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
    await settle();
    // The checked entry is disabled here, so focus goes to the first enabled one.
    expect(document.activeElement).toBe(q('b'));
    q('b')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    expect(document.activeElement).toBe(q('c'));
    q('c')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    expect(document.activeElement).toBe(q('b'));
    q('b')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true }));
    await settle();
    expect(panel()).toBeNull();
    expect(document.activeElement).toBe(q('move'));
    // The menu's own level leaves the submenu's entries out.
    q('move')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
    expect(document.activeElement).toBe(q('delete'));

    // Enter (a click without a pointer) opens it and focuses into it; Escape closes only it.
    q('move')!.click();
    await settle();
    expect(document.activeElement).toBe(q('b'));
    q('b')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await settle();
    expect(panel()).toBeNull();
    expect(document.querySelector('[data-context-menu]')).not.toBeNull();
    expect(document.activeElement).toBe(q('move'));
    q('move')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await settle();
    expect(document.querySelector('[data-context-menu]')).toBeNull();
  });
});

describe('TMenuSubmenu on a touch screen', () => {
  it('opens in the menu’s place under a back row, which goes back', async () => {
    stubPointer('touch');
    const chosen: string[] = [];
    const menu = mountMenu(chosen);
    await menu.open();
    q('move')!.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'touch' }));
    q('move')!.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 1 }));
    await settle();
    const menuEl = document.querySelector<HTMLElement>('[data-context-menu]')!;
    expect(menuEl.hasAttribute('data-menu-drilled')).toBe(true);
    expect(panel()!.classList.contains('t-menu-submenu__flyout')).toBe(false);
    expect(panel()!.closest('.t-menu-submenu--drilled')).not.toBeNull();
    const back = document.querySelector<HTMLButtonElement>('[data-menu-submenu-back]')!;
    expect(back.textContent).toContain('Move to');
    expect(q('move')).toBeNull();

    back.click();
    await settle();
    expect(menuEl.hasAttribute('data-menu-drilled')).toBe(false);
    expect(panel()).toBeNull();
    expect(q('move')).not.toBeNull();

    q('move')!.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 1 }));
    await settle();
    q('c')!.click();
    await settle();
    expect(chosen).toEqual(['c']);
  });

  it('starts at the top again the next time the menu opens', async () => {
    stubPointer('touch');
    const menu = mountMenu([]);
    await menu.open();
    q('move')!.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 1 }));
    await settle();
    document.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true }));
    await settle();
    await menu.open();
    expect(document.querySelector('[data-context-menu]')!.hasAttribute('data-menu-drilled')).toBe(false);
    expect(q('move')).not.toBeNull();
  });
});
