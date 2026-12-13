/**
 * A user message says where it stands until the server took it (`ChatMessage.delivery`): waiting for
 * its upload, sending, not sent (with the reason, Resend and Edit), or unconfirmed (with Check). Once
 * it got there nothing is said. `TChatApp` hands Resend, Check and the edit of a message that was not
 * sent to the `useChatThreads` whose messages it shows, and emits them without one.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, shallowRef, type App, type Component } from 'vue';
import TThreadMessage from '../../src/components/chat/TThreadMessage.vue';
import { provideChatThreads } from '../../src/headless/chat-approvals-key';
import { createApprovalQueue } from '../../src/headless/approval-queue';
import type { ChatMessage } from '../../src/headless/useChat';
import { en } from '../../src/locales/en';
import { formatAiMessage } from '../../src/i18n/index';

const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(component: Component, props: () => Record<string, unknown>, setup?: () => void): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({
    setup: () => {
      setup?.();
      return () => h(component, props());
    },
  }));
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

const user = (patch: Partial<ChatMessage> = {}): ChatMessage => ({ id: 'm_1', role: 'user', content: 'Plan my trip', createdAt: '', ...patch });
const line = (el: HTMLElement) => el.querySelector<HTMLElement>('.t-thread-message__delivery');

describe('TThreadMessage delivery line', () => {
  it('says nothing for a message read from the server or one that got there', async () => {
    for (const message of [user(), user({ delivery: 'sent' })]) {
      const el = mount(TThreadMessage, () => ({ message }));
      await settle();
      expect(line(el)).toBeNull();
      app?.unmount();
    }
  });

  it('waits for its upload, then says it is sending, as status lines without actions', async () => {
    for (const [delivery, words] of [['uploading', en.chat.deliveryUploading], ['sending', en.chat.deliverySending]] as const) {
      const el = mount(TThreadMessage, () => ({ message: user({ delivery }) }));
      await settle();
      expect(line(el)!.getAttribute('role')).toBe('status');
      expect(line(el)!.textContent?.trim()).toBe(words);
      expect(line(el)!.querySelector('button')).toBeNull();
      app?.unmount();
    }
  });

  it('not sent: the reason, Resend, and Edit opens the editor and sends the new text', async () => {
    const resend = vi.fn();
    const edit = vi.fn();
    const el = mount(TThreadMessage, () => ({
      message: user({ delivery: 'rejected', error: 'You have reached your weekly usage limit.', errorCode: 'AI_USAGE_LIMIT_REACHED' }),
      onResend: resend,
      onEdit: edit,
    }));
    await settle();
    expect(line(el)!.getAttribute('role')).toBe('alert');
    expect(line(el)!.textContent).toContain(formatAiMessage(en.chat.deliveryRejected, { reason: 'You have reached your weekly usage limit.' }));

    el.querySelector<HTMLButtonElement>('[data-delivery-resend]')!.click();
    expect(resend).toHaveBeenCalledWith('m_1');

    el.querySelector<HTMLButtonElement>('[data-delivery-edit]')!.click();
    await settle();
    const editor = el.querySelector<HTMLTextAreaElement>('.t-thread-message__editor-input')!;
    editor.value = 'Plan my trip to Kyoto';
    editor.dispatchEvent(new Event('input'));
    editor.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
    expect(edit).toHaveBeenCalledWith('m_1', 'Plan my trip to Kyoto');
  });

  it('a message that never reached the server says so in the client\'s words', async () => {
    const el = mount(TThreadMessage, () => ({
      message: user({ delivery: 'rejected', error: 'The message did not reach the server', errorCode: 'AI_CLIENT_MESSAGE_NOT_FOUND' }),
    }));
    await settle();
    expect(line(el)!.textContent).toContain(formatAiMessage(en.chat.deliveryRejected, { reason: en.chat.deliveryLost }));
  });

  it('unconfirmed: says so, explains behind the info button, and Check asks again', async () => {
    const check = vi.fn();
    const el = mount(TThreadMessage, () => ({ message: user({ delivery: 'unconfirmed' }), onCheckDelivery: check }));
    await settle();
    expect(line(el)!.textContent).toContain(en.chat.deliveryUnconfirmed);
    expect(line(el)!.textContent).not.toContain(en.chat.deliveryUnconfirmedInfo);
    el.querySelector<HTMLButtonElement>('[data-delivery-check]')!.click();
    expect(check).toHaveBeenCalledWith('m_1');
  });

  it('a record to read offers no actions', async () => {
    const el = mount(TThreadMessage, () => ({ message: user({ delivery: 'rejected', error: 'No' }), readonly: true }));
    await settle();
    expect(line(el)).not.toBeNull();
    expect(line(el)!.querySelector('button')).toBeNull();
  });
});

describe('TChatApp and a message that did not get through', () => {
  const messages: ChatMessage[] = [
    user({ id: 'm_1', delivery: 'rejected', error: 'No' }),
    user({ id: 'm_2', content: 'And the hotel', delivery: 'unconfirmed' }),
  ];
  const props = (extra: Record<string, unknown> = {}) => () => ({ sidebarStorageKey: null, autoApplyTheme: false, messages, ...extra });

  it('hands Resend, Check and the edit to the conversation\'s useChatThreads', async () => {
    const delivery = { resend: vi.fn(async () => {}), check: vi.fn(async () => {}), edit: vi.fn(async () => {}) };
    const emitted = { resend: vi.fn(), check: vi.fn(), edit: vi.fn() };
    const el = mount(
      TChatApp,
      props({ onResend: emitted.resend, onCheckDelivery: emitted.check, onEdit: emitted.edit }),
      () => provideChatThreads({ messages: shallowRef(messages), approvals: createApprovalQueue({ sources: [] }), delivery }),
    );
    await settle();

    el.querySelector<HTMLButtonElement>('[data-delivery-resend]')!.click();
    el.querySelector<HTMLButtonElement>('[data-delivery-check]')!.click();
    el.querySelector<HTMLButtonElement>('[data-delivery-edit]')!.click();
    await settle();
    const editor = el.querySelector<HTMLTextAreaElement>('.t-thread-message__editor-input')!;
    editor.value = 'Plan it';
    editor.dispatchEvent(new Event('input'));
    editor.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));

    expect(delivery.resend).toHaveBeenCalledWith('m_1');
    expect(delivery.check).toHaveBeenCalledWith('m_2');
    expect(delivery.edit).toHaveBeenCalledWith('m_1', 'Plan it');
    expect(emitted.resend).not.toHaveBeenCalled();
    expect(emitted.check).not.toHaveBeenCalled();
    expect(emitted.edit).not.toHaveBeenCalled();
  });

  it('emits them without one', async () => {
    const emitted = { resend: vi.fn(), check: vi.fn() };
    const el = mount(TChatApp, props({ onResend: emitted.resend, onCheckDelivery: emitted.check }));
    await settle();
    el.querySelector<HTMLButtonElement>('[data-delivery-resend]')!.click();
    el.querySelector<HTMLButtonElement>('[data-delivery-check]')!.click();
    expect(emitted.resend).toHaveBeenCalledWith('m_1');
    expect(emitted.check).toHaveBeenCalledWith('m_2');
  });
});
