/**
 * Two places for an app's own content that do not take over a whole region,
 * mounted for real:
 *
 * - `#user-content` on a user message (`TThreadMessage`, passed through by
 *   `TChatApp` the way `agent-mark` is): given the message, between the
 *   attachments and the bubble; absent without the slot, no empty bubble for a
 *   message with no text, and an empty slot takes no room;
 * - `#landing-composer-top` (`TChatApp`) / `#composer-top` (`TLandingPage`):
 *   the landing composer's `#top`, with `narrow`, on the landing page only.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App, type Component } from 'vue';
import type { ChatMessage } from '../../src/headless/useChat';

const { default: TThreadMessage } = await import('../../src/components/chat/TThreadMessage.vue');
const { default: TLandingPage } = await import('../../src/components/chat/TLandingPage.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(component: Component, props: () => Record<string, unknown>, slots?: Record<string, (props?: any) => unknown>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  const Root = defineComponent({ setup: () => () => h(component, props(), slots) });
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

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

const handedOver: ChatMessage = {
  id: 'u1',
  role: 'user',
  content: 'Look at these two reports',
  createdAt: '',
  attachments: [{ id: 'f1', name: 'shot.png', size: 10, type: 'image/png' } as never],
  metadata: { items: ['r1', 'r2'] },
};

const cards = (scope: { message: ChatMessage }) =>
  ((scope.message.metadata?.items as string[] | undefined) ?? []).map((id) => h('div', { class: 'card', 'data-id': id }, id));

describe('TThreadMessage #user-content', () => {
  it('renders the slot with the message, between the attachments and the bubble', async () => {
    let given: ChatMessage | undefined;
    const el = mount(TThreadMessage, () => ({ message: handedOver }), {
      'user-content': (scope: { message: ChatMessage }) => {
        given = scope.message;
        return cards(scope);
      },
    });
    await settle();
    expect(given).toBe(handedOver);
    const content = el.querySelector('.t-thread-message__user-content')!;
    expect([...content.querySelectorAll('.card')].map((c) => c.getAttribute('data-id'))).toEqual(['r1', 'r2']);
    expect(content.previousElementSibling?.classList.contains('t-thread-message__attachments')).toBe(true);
    expect(content.nextElementSibling?.classList.contains('t-thread-message__bubble--user')).toBe(true);
  });

  it('is not rendered without the slot, and the message is what it was', async () => {
    const el = mount(TThreadMessage, () => ({ message: handedOver }));
    await settle();
    expect(el.querySelector('.t-thread-message__user-content')).toBeNull();
    const attachments = el.querySelector('.t-thread-message__attachments')!;
    expect(attachments.nextElementSibling?.classList.contains('t-thread-message__bubble--user')).toBe(true);
  });

  it('shows only the cards for a message with no text', async () => {
    const el = mount(TThreadMessage, () => ({ message: { ...handedOver, content: '', attachments: undefined } }), {
      'user-content': cards,
    });
    await settle();
    expect(el.querySelectorAll('.card')).toHaveLength(2);
    expect(el.querySelector('.t-thread-message__bubble--user')).toBeNull();
  });

  it('is only on user messages', async () => {
    const el = mount(TThreadMessage, () => ({ message: { id: 'a1', role: 'assistant', content: 'Done.', createdAt: '' } }), {
      'user-content': () => h('div', { class: 'card' }),
    });
    await settle();
    expect(el.querySelector('.card')).toBeNull();
  });

  it('is passed through by TChatApp without taking over the message', async () => {
    const el = mount(
      TChatApp,
      () => ({
        sidebarStorageKey: null,
        autoApplyTheme: false,
        activeThreadId: 'A',
        inputText: '',
        enableEdit: true,
        messages: [handedOver, { id: 'a1', role: 'assistant', content: 'Read them.', createdAt: '' }],
      }),
      { 'user-content': cards },
    );
    await settle();
    const user = el.querySelector('[data-message-id="u1"] .t-thread-message--user')!;
    expect(user.querySelectorAll('.t-thread-message__user-content .card')).toHaveLength(2);
    // Still the built-in message: its bubble and its edit button.
    expect(user.querySelector('.t-thread-message__bubble--user')?.textContent?.trim()).toBe('Look at these two reports');
    expect(user.querySelector('.t-thread-message__actions--user')).not.toBeNull();
    expect(el.querySelector('[data-message-id="a1"] .card')).toBeNull();
  });

  it('takes no room when nothing in it rendered', () => {
    const sfc = readFileSync(resolve(__dirname, '../../src/components/chat/TThreadMessage.vue'), 'utf8');
    const css = (/<style[^>]*>([\s\S]*?)<\/style>/.exec(sfc)?.[1] ?? '').replace(/\/\*[\s\S]*?\*\//g, '');
    expect(css).toMatch(/\.t-thread-message__user-content:not\(:has\(> \*\)\)\s*\{\s*display\s*:\s*none/);
  });
});

describe('landing composer top', () => {
  it('TLandingPage #composer-top renders in the composer wrapper, before the box', async () => {
    const el = mount(TLandingPage, () => ({ modelValue: '' }), {
      'composer-top': () => h('div', { class: 'chip' }, 'Report #12'),
    });
    await settle();
    const top = el.querySelector('.t-landing__hero .t-thread-composer-wrap > .t-thread-composer__top')!;
    expect(top.querySelector('.chip')?.textContent).toBe('Report #12');
    expect(top.nextElementSibling?.classList.contains('t-thread-composer')).toBe(true);
  });

  it('TLandingPage has no top without the slot', async () => {
    const el = mount(TLandingPage, () => ({ modelValue: '' }));
    await settle();
    expect(el.querySelector('.t-thread-composer__top')).toBeNull();
  });

  function chat(slots: Record<string, (props?: any) => unknown>, extra: Record<string, unknown> = {}): HTMLElement {
    return mount(
      TChatApp,
      () => ({ sidebarStorageKey: null, autoApplyTheme: false, activeThreadId: undefined, messages: [], inputText: '', ...extra }),
      slots,
    );
  }

  it('TChatApp #landing-composer-top reaches the landing composer with narrow', async () => {
    let narrow: unknown;
    const el = chat({
      'landing-composer-top': (props: { narrow: boolean }) => {
        narrow = props.narrow;
        return h('div', { class: 'chip' });
      },
    });
    await settle();
    expect(el.querySelector('.t-landing .t-thread-composer__top .chip')).not.toBeNull();
    expect(narrow).toBe(false);
  });

  it('TChatApp #landing-composer-top is not in a conversation', async () => {
    const el = chat(
      { 'landing-composer-top': () => h('div', { class: 'chip' }) },
      { activeThreadId: 'A', messages: [{ id: 'u1', role: 'user', content: 'Hi', createdAt: '' }] },
    );
    await settle();
    expect(el.querySelector('.t-landing')).toBeNull();
    expect(el.querySelector('.chip')).toBeNull();
  });
});
