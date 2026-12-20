/**
 * `TSecuritySettings` parts: a page can show two-factor and the sessions
 * apart, each part loads only what it shows, and an empty sessions list is
 * the framework's empty state rather than a line of hint text.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App, type Ref } from 'vue';
import TSecuritySettings from '../../src/components/settings/TSecuritySettings.vue';
import type { SecuritySettingsPart } from '../../src/components/settings/security-settings';
import { createAiI18n } from '../../src/i18n';
import { en } from '../../src/locales/en';

const SESSION = { id: 's-1', deviceInfo: 'Firefox on Linux', ipAddress: '10.0.0.1', lastActivityTime: '2026-12-01T00:00:00Z' };

function fakeController(opts: { sessions?: unknown[]; sessionsLoading?: boolean; error?: string } = {}) {
  return {
    twoFactor: ref({ isEnabled: true, supportedTypes: [], isTotpEnabled: false, methods: [] }),
    totpSetup: ref(null),
    beginTotp: vi.fn(async () => true),
    confirmTotp: vi.fn(async () => true),
    sessions: ref(opts.sessions ?? []),
    sessionsLoading: ref(opts.sessionsLoading ?? false),
    otherSessions: ref(opts.sessions ?? []),
    passkeys: ref([]),
    passkeySupported: false,
    busy: ref(false),
    error: ref(opts.error ?? null),
    stepUp: null,
    load: vi.fn(async () => {}),
    loadSessions: vi.fn(async () => {}),
    loadPasskeys: vi.fn(async () => {}),
    revokeSession: vi.fn(async () => true),
    revokeAllSessions: vi.fn(async () => true),
    isCurrentSession: () => false,
  };
}

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(
  ctrl: ReturnType<typeof fakeController>,
  parts?: Ref<readonly SecuritySettingsPart[]> | readonly SecuritySettingsPart[],
  extra: Record<string, unknown> = {},
): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({
    setup() {
      createAiI18n(en);
      return () => {
        const value = parts && 'value' in parts ? parts.value : parts;
        return h(TSecuritySettings, { controller: ctrl as never, ...(value ? { parts: value } : {}), ...extra });
      };
    },
  });
  app = createApp(Root);
  app.mount(host);
  await nextTick();
  await nextTick();
  return host;
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
});

describe('TSecuritySettings parts', () => {
  it('renders and loads both parts by default', async () => {
    const ctrl = fakeController({ sessions: [SESSION] });
    const root = await mount(ctrl);

    expect(root.textContent).toContain(en.securitySettings.twoFactorTitle);
    expect(root.textContent).toContain(en.securitySettings.sessionsTitle);
    expect(root.textContent).toContain('Firefox on Linux');
    expect(ctrl.load).toHaveBeenCalledTimes(1);
    expect(ctrl.loadSessions).toHaveBeenCalledTimes(1);
  });

  it('sessions alone: no two-factor, and the two-factor status is not requested', async () => {
    const ctrl = fakeController({ sessions: [SESSION] });
    const root = await mount(ctrl, ['sessions']);

    expect(root.textContent).not.toContain(en.securitySettings.twoFactorTitle);
    expect(root.textContent).toContain(en.securitySettings.sessionsTitle);
    expect(ctrl.load).not.toHaveBeenCalled();
    expect(ctrl.loadSessions).toHaveBeenCalledTimes(1);
  });

  it('two-factor alone: no sessions, and the sessions are not requested', async () => {
    const ctrl = fakeController();
    const root = await mount(ctrl, ['twoFactor']);

    expect(root.textContent).toContain(en.securitySettings.twoFactorTitle);
    expect(root.textContent).not.toContain(en.securitySettings.sessionsTitle);
    expect(ctrl.load).toHaveBeenCalledTimes(1);
    expect(ctrl.loadSessions).not.toHaveBeenCalled();
  });

  it('a part shown later loads then, once', async () => {
    const ctrl = fakeController();
    const parts = ref<readonly SecuritySettingsPart[]>(['twoFactor']);
    await mount(ctrl, parts);
    expect(ctrl.loadSessions).not.toHaveBeenCalled();

    parts.value = ['sessions'];
    await nextTick();
    expect(ctrl.loadSessions).toHaveBeenCalledTimes(1);

    parts.value = ['twoFactor', 'sessions'];
    await nextTick();
    expect(ctrl.loadSessions).toHaveBeenCalledTimes(1);
    expect(ctrl.load).toHaveBeenCalledTimes(1);
  });

  it('the sessions part alone shows the error line, once', async () => {
    const root = await mount(fakeController({ error: 'Could not sign that device out' }), ['sessions']);
    const alerts = Array.from(root.querySelectorAll('[role="alert"]')).filter((el) => el.textContent?.includes('Could not sign'));
    expect(alerts).toHaveLength(1);
  });

  it('with both parts the error line shows once, in the two-factor group', async () => {
    const root = await mount(fakeController({ error: 'Nope' }));
    const alerts = Array.from(root.querySelectorAll('[role="alert"]')).filter((el) => el.textContent?.includes('Nope'));
    expect(alerts).toHaveLength(1);
  });
});

describe('TSecuritySettings sessions empty state', () => {
  it('no sessions is the framework empty state, not a hint paragraph', async () => {
    const root = await mount(fakeController({ sessions: [] }), ['sessions']);
    const empty = root.querySelector('[data-state="empty"]');
    expect(empty).not.toBeNull();
    expect(empty!.classList.contains('is-compact')).toBe(true);
    expect(empty!.textContent).toContain(en.securitySettings.noSessions);
    expect(root.querySelector('.t-settings-field__hint')).toBeNull();
  });

  it('while the first read is in flight it is loading, not empty', async () => {
    const root = await mount(fakeController({ sessions: [], sessionsLoading: true }), ['sessions']);
    expect(root.querySelector('[data-state="loading"]')).not.toBeNull();
    expect(root.querySelector('[data-state="empty"]')).toBeNull();
  });
});

describe('TSecuritySettings titles', () => {
  it('draws both group headings by default', async () => {
    const root = await mount(fakeController());
    const headings = Array.from(root.querySelectorAll('.t-setting-group__title')).map((el) => el.textContent?.trim());
    expect(headings).toEqual([en.securitySettings.twoFactorTitle, en.securitySettings.sessionsTitle]);
    expect(root.querySelector('section[aria-label]')).toBeNull();
  });

  it('titles=false draws no heading; each group keeps its name as the section label', async () => {
    const root = await mount(fakeController({ sessions: [SESSION] }), undefined, { titles: false });
    expect(root.querySelector('.t-setting-group__title')).toBeNull();
    expect(root.querySelector('.t-setting-group__head')).toBeNull();
    const labels = Array.from(root.querySelectorAll('section.t-setting-group')).map((el) => el.getAttribute('aria-label'));
    expect(labels).toEqual([en.securitySettings.twoFactorTitle, en.securitySettings.sessionsTitle]);
    expect(root.textContent).toContain('Firefox on Linux');
  });

  it('sessions alone without a heading', async () => {
    const root = await mount(fakeController({ sessions: [SESSION] }), ['sessions'], { titles: false });
    expect(root.textContent).not.toContain(en.securitySettings.sessionsTitle);
    expect(root.querySelector('section.t-setting-group')?.getAttribute('aria-label')).toBe(en.securitySettings.sessionsTitle);
  });
});
