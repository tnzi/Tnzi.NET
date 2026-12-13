/**
 * `TUsageIndicator`, mounted: the ring draws the tightest limit in its colour
 * (warning from 80 %, danger from 90 %) and is named by it; the panel lists
 * every limit tightest first, with a status word for a source without a share;
 * a row emits `select`; a stale reading stays with the time it was read; no
 * ring without a limit. And `TChatApp` puts it in the account bar.
 */
import { afterEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';
import TUsageIndicator from '../../src/components/context/TUsageIndicator.vue';
import TChatApp from '../../src/components/chat/TChatApp.vue';
import { createAiI18n } from '../../src/i18n';
import { zhCn } from '../../src/locales/zh-cn';
import type { UsageSource } from '../../src/headless/usage-indicator';

let app: App | null = null;
let host: HTMLElement | null = null;

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

const HOUR = 60 * 60 * 1000;

async function settle(): Promise<void> {
  for (let i = 0; i < 4; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

async function mount(component: unknown, props: Record<string, unknown>, zh = false): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({
    setup() {
      if (zh) createAiI18n(zhCn);
      return () => h(component as never, props);
    },
  });
  app = createApp(Root);
  app.mount(host);
  await settle();
  return host;
}

function ring(root: HTMLElement): HTMLButtonElement | null {
  return root.querySelector<HTMLButtonElement>('[data-usage-indicator]');
}

async function openPanel(root: HTMLElement): Promise<HTMLElement> {
  ring(root)!.click();
  await settle();
  return document.querySelector<HTMLElement>('[data-usage-panel]')!;
}

function sources(): UsageSource[] {
  const soon = new Date(Date.now() + 2 * HOUR + 13 * 60 * 1000).toISOString();
  return [
    { id: 'weekly', name: 'Weekly', share: 0.42, resetsAt: new Date(Date.now() + 3 * 24 * HOUR).toISOString() },
    { id: 'session', name: '5-hour window', share: 0.85, resetsAt: soon },
    { id: 'max', name: 'Claude Max', status: 'ok' },
  ];
}

describe('TUsageIndicator', () => {
  it('draws 85 % on the 5-hour window in the warning colour, named by it, and lists it first', async () => {
    const root = await mount(TUsageIndicator, { sources: sources() });
    const button = ring(root)!;
    expect(button.dataset.tone).toBe('warning');
    expect(button.className).toContain('is-warning');
    expect(button.getAttribute('aria-label')).toBe('Usage limits: 5-hour window, 85% used');
    expect(button.getAttribute('aria-haspopup')).toBe('dialog');
    const fill = button.querySelectorAll('circle')[1]!;
    const circumference = Number(fill.getAttribute('stroke-dasharray'));
    expect(Number(fill.getAttribute('stroke-dashoffset'))).toBeCloseTo(circumference * 0.15);

    const panel = await openPanel(root);
    expect(panel.getAttribute('role')).toBe('dialog');
    const rows = [...panel.querySelectorAll<HTMLElement>('[data-usage-row]')];
    expect(rows.map((r) => r.dataset.usageRow)).toEqual(['session', 'weekly', 'max']);
    expect(rows[0]!.textContent).toContain('85%');
    expect(rows[0]!.textContent).toContain('Resets in 2 hr 13 min');
    expect(rows[0]!.querySelector('.t-progress--warning')).not.toBeNull();
  });

  it('shows a status-only source as a word, without a bar or a percentage', async () => {
    const root = await mount(TUsageIndicator, {
      sources: [
        { id: 'weekly', name: 'Weekly', share: 0.5 },
        { id: 'max', name: 'Claude Max', status: 'near' },
      ],
    });
    expect(ring(root)!.getAttribute('aria-label')).toBe('Usage limits: Claude Max, Near limit');
    expect(ring(root)!.dataset.tone).toBe('warning');
    const panel = await openPanel(root);
    const first = panel.querySelector<HTMLElement>('[data-usage-row]')!;
    expect(first.dataset.usageRow).toBe('max');
    expect(first.textContent).toContain('Near limit');
    expect(first.textContent).not.toContain('%');
    expect(first.querySelector('.t-progress')).toBeNull();
  });

  it('is in the danger colour from 90 %', async () => {
    const at90 = await mount(TUsageIndicator, { sources: [{ id: 's', name: 'S', share: 0.9 }] });
    expect(ring(at90)!.dataset.tone).toBe('danger');
    app?.unmount();
    host?.remove();
    const exhausted = await mount(TUsageIndicator, { sources: [{ id: 's', name: 'S', status: 'exhausted' }] });
    expect(ring(exhausted)!.dataset.tone).toBe('danger');
    app?.unmount();
    host?.remove();
    const below = await mount(TUsageIndicator, { sources: [{ id: 's', name: 'S', share: 0.79 }] });
    expect(ring(below)!.dataset.tone).toBe('accent');
  });

  it('draws no ring without limits', async () => {
    expect(ring(await mount(TUsageIndicator, { sources: [] }))).toBeNull();
    app?.unmount();
    host?.remove();
    expect(ring(await mount(TUsageIndicator, { sources: null }))).toBeNull();
    app?.unmount();
    host?.remove();
    expect(ring(await mount(TUsageIndicator, { sources: [{ id: 'x', name: 'X' }] }))).toBeNull();
  });

  it('keeps a stale reading visible with the time it was read', async () => {
    const readAt = new Date(2026, 11, 12, 14, 5);
    const root = await mount(TUsageIndicator, { sources: sources(), stale: true, readAt });
    const time = readAt.toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' });
    expect(ring(root)!.dataset.tone).toBe('warning');
    expect(ring(root)!.getAttribute('aria-label')).toBe(`Usage limits: 5-hour window, 85% used, Read at ${time}`);
    const panel = await openPanel(root);
    expect(panel.querySelectorAll('[data-usage-row]')).toHaveLength(3);
    expect(panel.querySelector('[data-usage-read-at]')!.textContent).toBe(`Read at ${time}`);
  });

  it('says nothing about when it was read while the reading is fresh', async () => {
    const root = await mount(TUsageIndicator, { sources: sources(), stale: false, readAt: new Date() });
    const panel = await openPanel(root);
    expect(panel.querySelector('[data-usage-read-at]')).toBeNull();
  });

  it('emits select with the source when a row is clicked, and closes', async () => {
    const picked: UsageSource[] = [];
    const root = await mount(TUsageIndicator, { sources: sources(), onSelect: (s: UsageSource) => picked.push(s) });
    const panel = await openPanel(root);
    panel.querySelector<HTMLButtonElement>('[data-usage-row="weekly"]')!.click();
    await settle();
    expect(picked.map((s) => s.id)).toEqual(['weekly']);
    expect(document.querySelector('[data-usage-panel]')).toBeNull();
  });

  it('speaks the page language', async () => {
    const root = await mount(TUsageIndicator, { sources: [{ id: 's', name: '5 小时', share: 0.5 }] }, true);
    expect(ring(root)!.getAttribute('aria-label')).toBe('用量上限：5 小时，已用 50%');
  });
});

describe('TChatApp usage ring', () => {
  it('sits in the account bar beside the avatar and passes a row out as usage-select', async () => {
    const picked: UsageSource[] = [];
    const root = await mount(TChatApp, {
      sidebarStorageKey: null,
      autoApplyTheme: false,
      showAccountBar: true,
      accountName: 'Ada',
      usageSources: sources(),
      'onUsage-select': (s: UsageSource) => picked.push(s),
    });
    const bar = root.querySelector('.t-user-menu__bar')!;
    const button = bar.querySelector<HTMLButtonElement>('[data-usage-indicator]')!;
    expect(button).not.toBeNull();
    /* Right after the account button (avatar and name), outside it. */
    expect(bar.querySelector('.t-user-menu__trigger + .t-popover-root [data-usage-indicator]')).toBe(button);
    expect(button.closest('.t-user-menu__trigger')).toBeNull();
    button.click();
    await settle();
    document.querySelector<HTMLButtonElement>('[data-usage-row="session"]')!.click();
    await settle();
    expect(picked.map((s) => s.id)).toEqual(['session']);
  });

  it('has no ring without usage sources', async () => {
    const root = await mount(TChatApp, { sidebarStorageKey: null, autoApplyTheme: false, showAccountBar: true, usageSources: [] });
    expect(root.querySelector('[data-usage-indicator]')).toBeNull();
  });
});
