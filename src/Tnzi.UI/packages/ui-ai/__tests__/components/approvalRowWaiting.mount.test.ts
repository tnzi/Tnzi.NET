/**
 * The approval row (a card as one row of a list: two answers in the row and the rest below, a card
 * that asks for a code opens the full card, a row answered elsewhere shows its state, the countdown
 * runs out) and the waiting card (live countdown, cancel busy and its failure in a toast, one state
 * line and no button once over), mounted for real.
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue';
import TApprovalRow from '../../src/components/approvals/TApprovalRow.vue';
import TWaitingCard from '../../src/components/approvals/TWaitingCard.vue';
import TToastHost from '../../src/components/controls/TToastHost.vue';
import { toaster } from '../../src/components/controls/toast';
import type { ApprovalCardModel } from '../../src/headless/approval-card';
import type { WaitingCardModel } from '../../src/headless/waiting-card';

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(component: Component, props: () => Record<string, unknown>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({ setup: () => () => [h(component, props()), h(TToastHost)] });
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

const expires = (seconds = 300) => new Date(Date.now() + seconds * 1000).toISOString();
const button = (el: HTMLElement, id: string) => el.querySelector<HTMLButtonElement>(`[data-choice="${id}"]`)!;

beforeEach(() => {
  toaster.toast.clear();
});

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
  vi.useRealTimers();
});

function card(over: Partial<ApprovalCardModel> = {}): ApprovalCardModel {
  return {
    key: 'k1',
    icon: 'lucide:terminal',
    title: 'The agent wants to run a command',
    summary: null,
    fields: [],
    detail: { text: 'npm test\n--watch', mono: true },
    choices: [
      { id: 'once', label: 'Allow once', tone: 'allow', primary: true },
      { id: 'always', label: 'Always allow', tone: 'allow' },
      { id: 'no', label: 'Deny', tone: 'deny' },
    ],
    expiresAt: expires(),
    ...over,
  };
}

describe('TApprovalRow', () => {
  it('shows the title, one line of detail and the time; main answer and refusal in the row, the rest below', async () => {
    const choose = vi.fn();
    const el = mount(TApprovalRow, () => ({ card: card(), expiresText: (t: string) => `${t} left`, onChoose: choose }));
    await settle();
    expect(el.querySelector('[role="group"]')!.getAttribute('aria-label')).toBe('The agent wants to run a command');
    expect(el.querySelector('[data-approval-detail]')!.textContent).toBe('npm test');
    const time = el.querySelector('[data-approval-time]')!;
    expect(time.textContent).toMatch(/^(4:5\d|5:00)$/);
    expect(time.getAttribute('aria-label')).toBe(`${time.textContent} left`);

    const row = el.querySelector('.t-approval-row__actions')!;
    expect([...row.querySelectorAll('[data-choice]')].map((b) => b.getAttribute('data-choice'))).toEqual(['once', 'no']);
    const below = el.querySelector('[data-approval-more-choices]')!;
    expect([...below.querySelectorAll('[data-choice]')].map((b) => b.getAttribute('data-choice'))).toEqual(['always']);
    expect(button(el, 'once').className).toContain('t-button--primary');

    button(el, 'no').click();
    button(el, 'always').click();
    expect(choose.mock.calls).toEqual([['no'], ['always']]);
  });

  it('a card without a recommended answer shows its answers as peers: same style, card order, none tucked below', async () => {
    const choose = vi.fn();
    const peers = card({
      choices: [
        { id: 'pg', label: 'Postgres', tone: 'allow' },
        { id: 'sqlite', label: 'SQLite', tone: 'allow' },
        { id: 'no', label: 'Skip', tone: 'deny' },
      ],
    });
    const el = mount(TApprovalRow, () => ({ card: peers, expiresText: (t: string) => t, onChoose: choose }));
    await settle();
    const row = el.querySelector('.t-approval-row__actions')!;
    expect([...row.querySelectorAll('[data-choice]')].map((b) => b.getAttribute('data-choice'))).toEqual(['pg', 'sqlite', 'no']);
    expect(el.querySelector('[data-approval-more-choices]')).toBeNull();
    const classes = ['pg', 'sqlite', 'no'].map((id) => [...button(el, id).classList].filter((c) => c.startsWith('t-button--')).sort().join(' '));
    expect(new Set(classes).size).toBe(1);
    expect(classes[0]).toContain('t-button--secondary');
    button(el, 'sqlite').click();
    expect(choose.mock.calls).toEqual([['sqlite']]);
  });

  it('more peers than fit all go under the row, alike', async () => {
    const many = card({ choices: ['a', 'b', 'c', 'd'].map((id) => ({ id, label: id.toUpperCase(), tone: 'allow' as const })) });
    const el = mount(TApprovalRow, () => ({ card: many, expiresText: (t: string) => t }));
    await settle();
    expect(el.querySelector('.t-approval-row__actions [data-choice]')).toBeNull();
    const below = el.querySelector('[data-approval-more-choices]')!;
    expect([...below.querySelectorAll('[data-choice]')].map((b) => b.getAttribute('data-choice'))).toEqual(['a', 'b', 'c', 'd']);
    expect([...below.querySelectorAll('[data-choice]')].every((b) => b.className.includes('t-button--secondary'))).toBe(true);
  });

  it('a source is a link that opens the page’s way', async () => {
    const open = vi.fn();
    const el = mount(TApprovalRow, () => ({ card: card({ source: { label: 'From session Billing', href: '/s/7', open } }), expiresText: (t: string) => t }));
    await settle();
    const link = el.querySelector<HTMLAnchorElement>('a[data-approval-source]')!;
    expect(link.getAttribute('href')).toBe('/s/7');
    const click = new MouseEvent('click', { bubbles: true, cancelable: true });
    link.dispatchEvent(click);
    expect(click.defaultPrevented).toBe(true);
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('a card asking for a code has a single Open button that emits open', async () => {
    const open = vi.fn();
    const choose = vi.fn();
    const el = mount(TApprovalRow, () => ({
      card: card({ code: { length: 6, label: 'Code' } }),
      expiresText: (t: string) => t,
      onOpen: open,
      onChoose: choose,
    }));
    await settle();
    expect(el.querySelectorAll('[data-choice]')).toHaveLength(0);
    expect(el.querySelector('[data-approval-more-choices]')).toBeNull();
    el.querySelector<HTMLButtonElement>('[data-approval-open]')!.click();
    expect(open).toHaveBeenCalledTimes(1);
    expect(choose).not.toHaveBeenCalled();
  });

  it('a row answered elsewhere shows its state instead of the answers and the time', async () => {
    const el = mount(TApprovalRow, () => ({
      card: card(),
      expiresText: (t: string) => t,
      resolution: { status: 'approved', resolvedOn: 'phone', optionLabel: 'Allow once' },
    }));
    await settle();
    const state = el.querySelector('[data-approval-state]')!;
    expect(state.textContent).toBe('Approved on your phone');
    expect(state.getAttribute('data-approval-state')).toBe('approved');
    expect(state.className).toContain('is-allow');
    expect(state.getAttribute('title')).toBe('Allow once');
    expect(el.querySelectorAll('[data-choice]')).toHaveLength(0);
    expect(el.querySelector('[data-approval-time]')).toBeNull();
  });

  it('a resolution arriving later replaces the answers', async () => {
    const resolution = ref<null | { status: 'expired' }>(null);
    const el = mount(TApprovalRow, () => ({ card: card(), expiresText: (t: string) => t, resolution: resolution.value }));
    await settle();
    expect(el.querySelectorAll('.t-approval-row__actions [data-choice]')).toHaveLength(2);
    resolution.value = { status: 'expired' };
    await settle();
    expect(el.querySelector('[data-approval-state]')!.textContent).toBe('Timed out');
    expect(el.querySelectorAll('[data-choice]')).toHaveLength(0);
  });

  it('says expired once the time runs out, and busy or expired holds the answers', async () => {
    vi.useFakeTimers();
    const expired = vi.fn();
    const el = mount(TApprovalRow, () => ({ card: card({ expiresAt: expires(2) }), expiresText: (t: string) => t, onExpired: expired }));
    await settle();
    expect(button(el, 'once').disabled).toBe(false);
    await vi.advanceTimersByTimeAsync(3000);
    expect(expired).toHaveBeenCalledTimes(1);
    expect(button(el, 'once').disabled).toBe(true);
    expect(button(el, 'always').disabled).toBe(true);
    app?.unmount();
    host?.remove();
    vi.useRealTimers();

    const busy = mount(TApprovalRow, () => ({ card: card(), busy: true, expiresText: (t: string) => t }));
    await settle();
    expect(button(busy, 'once').disabled).toBe(true);
    expect(button(busy, 'no').disabled).toBe(true);
  });
});

function waiting(over: Partial<WaitingCardModel> = {}): WaitingCardModel {
  return {
    key: 'w1',
    event: 'Waiting for the build to finish',
    subject: { label: 'PR #42', href: 'https://example.test/pr/42' },
    deadlineAt: new Date(Date.now() + 90_000).toISOString(),
    status: 'waiting',
    ...over,
  };
}

describe('TWaitingCard', () => {
  it('shows the event, the subject link and a live countdown; says due at the deadline', async () => {
    vi.useFakeTimers();
    const due = vi.fn();
    const el = mount(TWaitingCard, () => ({ model: waiting(), onDue: due }));
    await settle();
    expect(el.querySelector('.t-waiting-card__event')!.textContent).toBe('Waiting for the build to finish');
    expect(el.querySelector<HTMLAnchorElement>('a[data-waiting-subject]')!.getAttribute('href')).toBe('https://example.test/pr/42');
    const countdown = () => el.querySelector('[data-waiting-countdown]')!.textContent;
    expect(countdown()).toBe('Wakes up in 1:30');
    await vi.advanceTimersByTimeAsync(30_000);
    expect(countdown()).toBe('Wakes up in 1:00');
    expect(due).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(61_000);
    expect(countdown()).toBe('Deadline reached');
    expect(due).toHaveBeenCalledTimes(1);
  });

  it('long waits read in hours, and a wait that gives up says so', async () => {
    const el = mount(TWaitingCard, () => ({ model: waiting({ deadlineAt: new Date(Date.now() + 2 * 3600_000 + 5 * 60_000 + 30_000).toISOString(), onDeadline: 'expire' }) }));
    await settle();
    expect(el.querySelector('[data-waiting-countdown]')!.textContent).toBe('Stops waiting in 2h 5m');
  });

  it('no cancel button without a cancel callback', async () => {
    const el = mount(TWaitingCard, () => ({ model: waiting() }));
    await settle();
    expect(el.querySelector('[data-waiting-cancel]')).toBeNull();
  });

  it('cancel is busy while it runs', async () => {
    let finish!: () => void;
    const cancel = vi.fn(() => new Promise<void>((resolve) => (finish = resolve)));
    const el = mount(TWaitingCard, () => ({ model: waiting(), cancel }));
    await settle();
    const stop = el.querySelector<HTMLButtonElement>('[data-waiting-cancel]')!;
    expect(stop.textContent?.trim()).toBe('Stop waiting');
    stop.click();
    await settle();
    expect(cancel).toHaveBeenCalledTimes(1);
    expect(stop.disabled).toBe(true);
    stop.click();
    expect(cancel).toHaveBeenCalledTimes(1);
    finish();
    await settle();
    expect(stop.disabled).toBe(false);
  });

  it('a failed cancel shows a toast and leaves the card as it was', async () => {
    const cancel = vi.fn(async () => {
      throw new Error('server down');
    });
    const el = mount(TWaitingCard, () => ({ model: waiting(), cancel }));
    await settle();
    el.querySelector<HTMLButtonElement>('[data-waiting-cancel]')!.click();
    await settle();
    expect(document.body.textContent).toContain("Couldn't stop the wait: server down");
    expect(el.querySelector('[data-waiting-countdown]')).not.toBeNull();
    expect(el.querySelector<HTMLButtonElement>('[data-waiting-cancel]')!.disabled).toBe(false);
  });

  it.each([
    ['event', 'It happened; the agent carried on'],
    ['deadline', 'Deadline reached; the agent carried on'],
    ['cancelled', 'Wait cancelled'],
    ['expired', 'Time ran out; the agent stopped waiting'],
  ] as const)('once over (%s) shows one state line and no countdown or cancel', async (status, text) => {
    const el = mount(TWaitingCard, () => ({ model: waiting({ status }), cancel: vi.fn() }));
    await settle();
    expect(el.querySelector('[data-waiting-state]')!.textContent).toBe(text);
    expect(el.querySelector('[data-waiting-countdown]')).toBeNull();
    expect(el.querySelector('[data-waiting-cancel]')).toBeNull();
    expect(el.querySelector('[data-waiting-status]')!.getAttribute('data-waiting-status')).toBe(status);
  });
});
