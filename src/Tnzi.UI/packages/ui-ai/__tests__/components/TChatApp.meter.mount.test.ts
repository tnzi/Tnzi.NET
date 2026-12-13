/**
 * `TChatApp` `meter`: the composer speaks only of the limits of what the
 * conversation runs on. The platform's windows (`/usage-limits/me`) warn in a
 * conversation on the platform's credentials (or with no meter), not in one on
 * the user's own subscription or key; those get their own notice, which once
 * dismissed stays away for the rest of its period.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, reactive, type App } from 'vue';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { en } = await import('../../src/locales/en');
const { USAGE_NOTICE_DISMISSALS_STORAGE_KEY } = await import('../../src/headless/usage-meter');

let app: App | null = null;
let host: HTMLElement | null = null;

const inHours = (h: number) => new Date(Date.now() + h * 3_600_000).toISOString();

/** A client whose `/usage-limits/me` says the session window is 85% used (past the 80% warning). */
function platformAt85() {
  const usage = {
    windows: [{
      window: 'Session', limited: true, durationMinutes: 300, usedPercent: 85,
      startedAt: inHours(-1), resetsAt: inHours(4), exceeded: false, warningReached: true,
    }],
    warningThreshold: 0.8,
    checkedAt: new Date().toISOString(),
  };
  return {
    get: vi.fn(async (url: string) =>
      url === '/usage-limits/me' ? { succeeded: true, data: usage } : { succeeded: false, data: null }),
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

const noticeText = (el: HTMLElement) => el.querySelector('.t-usage-limit-notice')?.textContent ?? null;

beforeEach(() => localStorage.removeItem(USAGE_NOTICE_DISMISSALS_STORAGE_KEY));

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

describe('TChatApp meter', () => {
  it('without a meter the platform warning shows, as before', async () => {
    const el = mountShell({ accountClient: platformAt85() });
    await settle();
    expect(noticeText(el)).toContain("You've used 85% of your session limit.");
  });

  it('on the platform meter the platform warning shows', async () => {
    const el = mountShell({ accountClient: platformAt85(), meter: { kind: 'platform' } });
    await settle();
    expect(noticeText(el)).toContain("You've used 85% of your session limit.");
  });

  it('on a subscription the platform warning does not show', async () => {
    const el = mountShell({
      accountClient: platformAt85(),
      meter: { kind: 'subscription', reading: { status: 'allowed', rateLimitType: 'five_hour', resetsAt: inHours(2) } },
    });
    await settle();
    expect(noticeText(el)).toBeNull();
  });

  it('a subscription close to its limit shows the subscription notice with its reset', async () => {
    const el = mountShell({
      accountClient: platformAt85(),
      meter: { kind: 'subscription', reading: { status: 'allowed_warning', rateLimitType: 'five_hour', resetsAt: inHours(2) } },
    });
    await settle();
    const text = noticeText(el)!;
    expect(text).toContain(en.usageLimits.subscriptionWarning);
    expect(text).toMatch(/Resets in (1 hr 59 min|2 hr)/);
    expect(text).not.toContain('session limit');
    expect(el.querySelector('.t-usage-limit-notice--warning')).not.toBeNull();
  });

  it('a dismissed subscription notice does not come back in the same period, even after a reload', async () => {
    const resetsAt = inHours(2);
    const meter = reactive({ kind: 'subscription' as const, reading: { status: 'allowed_warning', rateLimitType: 'five_hour', resetsAt } });
    let el = mountShell({ meter });
    await settle();
    (el.querySelector('.t-usage-limit-notice__dismiss') as HTMLButtonElement).click();
    await settle();
    expect(noticeText(el)).toBeNull();

    // Another reading for the same window and period.
    meter.reading = { ...meter.reading };
    await settle();
    expect(noticeText(el)).toBeNull();

    app!.unmount();
    host!.remove();
    el = mountShell({ meter: { kind: 'subscription', reading: { status: 'allowed_warning', rateLimitType: 'five_hour', resetsAt } } });
    await settle();
    expect(noticeText(el)).toBeNull();

    // The next period is a new notice.
    meter.reading = { ...meter.reading, resetsAt: inHours(7) };
    app!.unmount();
    host!.remove();
    el = mountShell({ meter });
    await settle();
    expect(noticeText(el)).toContain(en.usageLimits.subscriptionWarning);
  });

  it('an own key at 90% of its monthly cap shows its spending once', async () => {
    const el = mountShell({ accountClient: platformAt85(), meter: { kind: 'ownKey', spentUsd: 45, limitUsd: 50 } });
    await settle();
    const text = noticeText(el)!;
    expect(text).toContain("Your API key has used 90% of this month's limit ($45.00 of $50.00).");
    expect(text).not.toContain('session limit');

    (el.querySelector('.t-usage-limit-notice__dismiss') as HTMLButtonElement).click();
    await settle();
    expect(noticeText(el)).toBeNull();
  });

  it('an own key under 90% shows nothing', async () => {
    const el = mountShell({ accountClient: platformAt85(), meter: { kind: 'ownKey', spentUsd: 10, limitUsd: 50 } });
    await settle();
    expect(noticeText(el)).toBeNull();
  });

  it('a refusal still shows on any meter', async () => {
    const el = mountShell({
      meter: { kind: 'ownKey', spentUsd: 1, limitUsd: 50 },
      usageLimitNotice: { window: 'Session', resetsAt: inHours(1) },
    });
    await settle();
    expect(noticeText(el)).toContain(en.usageLimits.reachedSession);
  });
});
