/**
 * `TChatApp` behaviour that only shows once the shell is mounted:
 *
 * - its user-visible defaults come from the dictionary, so a product that
 *   provides `createAiI18n(zhCn)` does not get an English sidebar, landing
 *   page, composer and settings dialog;
 * - the built-in Account entry in the account menu opens the settings dialog
 *   on its Account section (it used to close the menu and do nothing);
 * - the landing composer refuses a second send while the first is still
 *   being read or uploaded.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { createAiI18n } = await import('../../src/i18n/index');
const { zhCn } = await import('../../src/locales/zh-cn');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;

function mountShell(props: Record<string, unknown>, messages?: typeof en): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({
    setup() {
      if (messages) createAiI18n(messages);
      return () => h(TChatApp, { sidebarStorageKey: null, autoApplyTheme: false, ...props });
    },
  });
  app = createApp(Root);
  app.mount(host);
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

describe('TChatApp defaults follow the dictionary', () => {
  it('renders the Chinese copy when the Chinese dictionary is provided', async () => {
    const el = mountShell({}, zhCn);
    await settle();

    expect(el.querySelector('.t-landing__headline')?.textContent?.trim()).toBe(zhCn.landing.greeting);
    expect(el.querySelector('.t-landing textarea')?.getAttribute('placeholder')).toBe(zhCn.landing.placeholder);
    expect(el.querySelector('.t-sidebar-section__head span')?.textContent?.trim()).toBe(zhCn.chat.threadsLabel);
  });

  it('keeps the English copy without a dictionary', async () => {
    const el = mountShell({});
    await settle();

    expect(el.querySelector('.t-landing__headline')?.textContent?.trim()).toBe('What can I do for you?');
    expect(el.querySelector('.t-sidebar-section__head span')?.textContent?.trim()).toBe('All tasks');
  });

  it('still lets a prop override the dictionary', async () => {
    const el = mountShell({ landingGreeting: 'Hi there', threadsLabel: 'History' }, zhCn);
    await settle();

    expect(el.querySelector('.t-landing__headline')?.textContent?.trim()).toBe('Hi there');
    expect(el.querySelector('.t-sidebar-section__head span')?.textContent?.trim()).toBe('History');
  });

  it('names the built-in settings sections in the current locale', async () => {
    const el = mountShell({ showAccountBar: true }, zhCn);
    await settle();
    (el.querySelector('.t-user-menu__trigger') as HTMLButtonElement).click();
    await settle();
    const settingsItem = [...el.querySelectorAll('.t-popover-menu__item')].find(
      (b) => b.textContent?.trim() === zhCn.sidebar.settings,
    ) as HTMLButtonElement;
    settingsItem.click();
    await settle();

    const navLabels = [...document.querySelectorAll('.t-settings__item')].map((b) => b.textContent?.trim());
    expect(navLabels).toEqual([zhCn.account.accountLabel, zhCn.settings.appearance, zhCn.settings.about]);
  });
});

describe('TChatApp account menu', () => {
  async function pick(el: HTMLElement, label: string): Promise<void> {
    (el.querySelector('.t-user-menu__trigger') as HTMLButtonElement).click();
    await settle();
    const item = [...el.querySelectorAll('.t-popover-menu__item')].find(
      (b) => b.textContent?.trim() === label,
    ) as HTMLButtonElement;
    item.click();
    await settle();
  }

  it('opens the settings dialog on the Account section from the Account entry', async () => {
    const onUserMenu = vi.fn();
    const onOpenSettings = vi.fn();
    const el = mountShell({
      showAccountBar: true,
      accountName: 'Ada',
      'onUser-menu': onUserMenu,
      'onOpen-settings': onOpenSettings,
    });
    await settle();

    // Land on another section first, so the test sees the dialog move.
    await pick(el, en.sidebar.settings);
    const about = [...document.querySelectorAll('.t-settings__item')].find(
      (b) => b.textContent?.trim() === en.settings.about,
    ) as HTMLButtonElement;
    about.click();
    await settle();
    (document.querySelector('.t-settings-dialog .t-dialog__close') as HTMLButtonElement).click();
    await settle();
    await new Promise((resolve) => setTimeout(resolve, 50));

    await pick(el, en.account.accountLabel);

    expect(document.querySelector('.t-settings')).not.toBeNull();
    expect(document.querySelector('.t-settings__item.is-active')?.textContent?.trim()).toBe(
      en.account.accountLabel,
    );
    expect(onUserMenu).toHaveBeenLastCalledWith('account');
    expect(onOpenSettings).toHaveBeenCalledTimes(2);
  });

  it('leaves the Account entry to the product when the built-in dialog is off', async () => {
    const onUserMenu = vi.fn();
    const onOpenSettings = vi.fn();
    const el = mountShell({
      showAccountBar: true,
      enableSettings: false,
      'onUser-menu': onUserMenu,
      'onOpen-settings': onOpenSettings,
    });
    await settle();

    await pick(el, en.account.accountLabel);

    expect(onUserMenu).toHaveBeenCalledWith('account');
    expect(onOpenSettings).not.toHaveBeenCalled();
    expect(document.querySelector('.t-settings')).toBeNull();
  });
});

describe('TChatApp landing composer', () => {
  it('does not send again while the first send is still in flight', async () => {
    const onSend = vi.fn();
    const el = mountShell({ isStreaming: true, inputText: 'second try', onSend });
    await settle();

    const textarea = el.querySelector('.t-landing textarea') as HTMLTextAreaElement;
    textarea.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    await settle();

    expect(onSend).not.toHaveBeenCalled();
  });
});

describe('TChatApp top bar on a new chat', () => {
  const title = (el: HTMLElement) => el.querySelector('.t-chat-app__workspace-switcher')?.textContent?.trim() ?? null;

  it('is empty whatever the sidebar mode, and keeps its height and controls', async () => {
    for (const initialSidebarMode of ['expanded', 'icon', 'hidden'] as const) {
      const el = mountShell({ brandName: 'Acme', initialSidebarMode });
      await settle();
      expect(el.querySelector('.t-chat-app__topbar')).not.toBeNull();
      expect(title(el)).toBeNull();
      expect(el.querySelector('.t-chat-app__topbar-spacer')).not.toBeNull();
      app?.unmount();
      host?.remove();
    }
  });

  it('with the sidebar hidden, the bar has the show-sidebar control and still no brand', async () => {
    const el = mountShell({ brandName: 'Acme', initialSidebarMode: 'hidden' });
    await settle();
    expect(el.querySelector('.t-chat-app__topbar-toggle')).not.toBeNull();
    expect(el.querySelector('.t-chat-app__topbar')?.textContent).not.toContain('Acme');
  });

  it('still names an open conversation and a view', async () => {
    let el = mountShell({ brandName: 'Acme', threadTitle: 'Quarterly numbers', activeThreadId: 't1', messages: [{ id: 'm1', role: 'user', content: 'hi' }] });
    await settle();
    expect(title(el)).toBe('Quarterly numbers');
    app?.unmount();
    host?.remove();

    el = mountShell({ brandName: 'Acme', builtinViews: ['agents'], view: 'agents' });
    await settle();
    expect(title(el)).toBe('Agents');
  });
});

describe('TChatApp command palette entry', () => {
  it('opens from the sidebar search entry, reports it through v-model, and from openCommandPalette()', async () => {
    const onOpen = vi.fn()
    const el = mountShell({
      enableCommandPalette: true,
      commandActions: [{ id: 'a', label: 'Alpha', run: vi.fn() }],
      'onUpdate:commandPaletteOpen': onOpen,
    })
    await settle()
    const entry = el.querySelector<HTMLButtonElement>('.t-chat-app__brand-search')
    expect(entry).not.toBeNull()
    expect(entry!.getAttribute('aria-keyshortcuts')).toMatch(/^(Control|Meta)\+K$/)
    entry!.click()
    await settle()
    expect(onOpen).toHaveBeenLastCalledWith(true)
    expect(document.querySelector('.t-cmdk')).not.toBeNull()
  })

  it('opens when the page sets command-palette-open, and has no entry when the palette is off', async () => {
    let el = mountShell({ enableCommandPalette: true, commandPaletteOpen: true, commandActions: [] })
    await settle()
    expect(document.querySelector('.t-cmdk')).not.toBeNull()
    app?.unmount()
    host?.remove()
    document.body.innerHTML = ''

    el = mountShell({ enableCommandPalette: false })
    await settle()
    expect(el.querySelector('[data-palette-entry]')).toBeNull()
  })

  it('puts a search entry at the top of the collapsed rail', async () => {
    const onOpen = vi.fn()
    const el = mountShell({ enableCommandPalette: true, initialSidebarMode: 'icon', commandActions: [], 'onUpdate:commandPaletteOpen': onOpen })
    await settle()
    const entry = el.querySelector<HTMLElement>('.t-chat-rail [data-palette-entry]')
    expect(entry).not.toBeNull()
    entry!.click()
    await settle()
    expect(onOpen).toHaveBeenLastCalledWith(true)
  })

  it('passes the palette options on and forwards what is typed', async () => {
    const onQuery = vi.fn()
    mountShell({
      enableCommandPalette: true,
      commandPaletteOpen: true,
      commandActions: [{ id: 'a', label: 'Alpha', category: 'Go', run: vi.fn() }],
      commandPaletteOptions: { placeholder: 'Find anything', categoryOrder: ['Go'] },
      'onCommandPaletteQuery': onQuery,
    })
    await settle()
    const input = document.querySelector<HTMLInputElement>('.t-cmdk__input')!
    expect(input.placeholder).toBe('Find anything')
    input.value = 'al'
    input.dispatchEvent(new Event('input'))
    await settle()
    expect(onQuery).toHaveBeenLastCalledWith('al')
  })
})
