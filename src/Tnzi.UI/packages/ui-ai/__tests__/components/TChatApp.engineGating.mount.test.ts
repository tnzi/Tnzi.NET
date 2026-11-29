/**
 * `TChatApp` with an `accountClient` asks the server whether it runs the
 * built-in agent engine (`GET /capabilities`, `ai-engine-v1`). Without it the
 * Personalization settings page (the profile the engine puts into its prompts)
 * and the `'artifacts'` view (what the engine's tools wrote) lead nowhere, as
 * in an application whose agents all run on external CLI runtimes, so the shell
 * leaves them out.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;

/** A client whose `/capabilities` answers `capabilities` (or fails with `null`); every other read fails. */
function accountClient(capabilities: string[] | null) {
  return {
    get: vi.fn(async (url: string) =>
      url === '/capabilities' && capabilities !== null
        ? { succeeded: true, data: { capabilities } }
        : { succeeded: false, data: null }),
    post: vi.fn(async () => ({ succeeded: false, data: null })),
    put: vi.fn(async () => ({ succeeded: false, data: null })),
    delete: vi.fn(async () => ({ succeeded: false, data: null })),
  };
}

function mountShell(props: Record<string, unknown>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({
    setup: () => () => h(TChatApp, { sidebarStorageKey: null, autoApplyTheme: false, ...props }),
  });
  app = createApp(Root);
  app.mount(host);
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

async function settingsSections(el: HTMLElement): Promise<string[]> {
  (el.querySelector('.t-user-menu__trigger') as HTMLButtonElement).click();
  await settle();
  const item = [...el.querySelectorAll('.t-popover-menu__item')].find(
    (b) => b.textContent?.trim() === en.sidebar.settings,
  ) as HTMLButtonElement;
  item.click();
  await settle();
  return [...document.querySelectorAll('.t-settings__item')].map((b) => b.textContent?.trim() ?? '');
}

function navLabels(el: HTMLElement): string[] {
  return [...el.querySelectorAll('.t-sidebar-nav__item')].map((b) => b.textContent?.trim() ?? '');
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

describe('TChatApp follows whether the server runs the built-in agent engine', () => {
  it('lists Personalization and the artifacts view when the server declares the engine', async () => {
    const client = accountClient(['ai-engine-v1']);
    const el = mountShell({ showAccountBar: true, accountClient: client, builtinViews: ['agents', 'artifacts'] });
    await settle();

    expect(client.get).toHaveBeenCalledWith('/capabilities');
    expect(navLabels(el)).toEqual(expect.arrayContaining([en.views.agents, en.views.artifacts]));
    expect(await settingsSections(el)).toContain(en.settings.personalization);
  });

  it('leaves both out when the server does not run the engine', async () => {
    const el = mountShell({ showAccountBar: true, accountClient: accountClient([]), builtinViews: ['agents', 'artifacts'] });
    await settle();

    expect(navLabels(el)).toContain(en.views.agents);
    expect(navLabels(el)).not.toContain(en.views.artifacts);
    const sections = await settingsSections(el);
    expect(sections).toContain(en.settings.usage);
    expect(sections).not.toContain(en.settings.personalization);
  });

  it('reads a failed capabilities call as no engine', async () => {
    const el = mountShell({ showAccountBar: true, accountClient: accountClient(null), builtinViews: ['artifacts'] });
    await settle();

    expect(navLabels(el)).not.toContain(en.views.artifacts);
    expect(await settingsSections(el)).not.toContain(en.settings.personalization);
  });

  it('keeps a consumer-filled Personalization page and its listed views without a client to ask', async () => {
    const el = mountShell({ showAccountBar: true, builtinViews: ['artifacts'] });
    await settle();

    expect(navLabels(el)).toContain(en.views.artifacts);
    app?.unmount();
    host?.remove();

    host = document.createElement('div');
    document.body.appendChild(host);
    const Root = defineComponent({
      setup: () => () =>
        h(
          TChatApp,
          { sidebarStorageKey: null, autoApplyTheme: false, showAccountBar: true, accountClient: accountClient([]) },
          { 'settings-personalization': () => h('p', 'mine') },
        ),
    });
    app = createApp(Root);
    app.mount(host);
    await settle();
    expect(await settingsSections(host)).toContain(en.settings.personalization);
  });
});
