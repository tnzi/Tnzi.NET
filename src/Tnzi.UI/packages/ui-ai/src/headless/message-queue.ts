/**
 * A conversation's queued messages: what the user writes while a turn of an external agent runs.
 * The queue lives on the server (`chat/threads/{threadId}/queue`): an agent whose turn can take
 * messages while it works gets each one at once and takes it in between two steps (`HandedOver`,
 * then `Delivered`); otherwise the server sends everything waiting as one turn when the turn ends.
 * A reload shows it again and it goes with the page closed. This lists it over the composer, queues
 * (with attachments), edits and removes its messages, and sends one now (handed to the running
 * agent, or, where the turn cannot take it, `sendNowStopsTurn`, the server stops the turn for it).
 * Messages the server held (the turn they waited for was stopped, failed or was interrupted, or their
 * own turn was refused) go only when the user sends one now or resumes them all (`resume`: one turn).
 * A message the agent took in (`Delivered`) is a user message of the conversation from then on: the
 * server keeps its row until the turn that took it ends, but it is not listed here, and its row
 * going away is not a turn that went out.
 *
 * The turn the server starts is not one this page started, so it does not stream here by itself:
 * when a listed message goes without the page taking it away, `onDelivered` says so and the caller
 * follows the conversation again (`useChatThreads().refreshThread`). A message seen gone while a
 * turn is still on screen (the server can start the next turn before this page's stream of the last
 * one ends) is owed: `onDelivered` fires when that turn ends here, even though the list is empty by then.
 * Right after a turn ends the queue is read a few times in quick succession, so what the server did
 * with the waiting messages (sent them, or held them because the turn was stopped or failed) shows at once.
 *
 * The same conversation can be open in another page, which can send, edit or remove what this one
 * lists. So the list is read again on an interval for as long as it shows anything: every
 * `intervalMs` while something in it waits to go, every `heldIntervalMs` while it only shows held
 * messages (which go only when someone acts on them, here or elsewhere). An empty list is not read
 * on an interval. It is also read at once when a turn of the conversation starts on this page, and
 * when the page is shown again or gains focus (listened for only while a conversation is followed).
 * Removing a message another page already sent or removed (`AI_QUEUED_MESSAGE_NOT_FOUND`) takes it
 * off the list without a failure.
 *
 * Only a turn with a server run can be queued behind (`available`): a built-in agent's turn lives
 * in the request that started it, and the server cannot see it running.
 *
 * Every message is queued with a delivery (`QueuedMessageDto.delivery`): `IntoTurn` is handed to the
 * running agent when that turn can take it, `AfterTurn` waits for the turn to end and goes with the
 * others as the next turn. A message queued without one goes the queue's default (`delivery`, set by
 * the `delivery` option). While it waits (`Queued` or `Held`) the user may change it (`setDelivery`);
 * `sendNextIntoTurn` moves the first one waiting for the turn's end into the turn. Every message is
 * queued with a client id (`QueueMessageRequestDto.clientMessageId`), so queueing it again cannot
 * queue it twice.
 */
import { computed, readonly, ref, shallowRef, type ComputedRef, type DeepReadonly, type Ref } from 'vue';
import {
  AiChatErrorCodes,
  type QueuedMessageDelivery,
  type QueuedMessageDto,
  type QueueMessageRequestDto,
  type useChatApi,
} from '@tnzi/core/services/ai';
import type { ChatThreadsOperation } from './chat-errors';
import { newClientMessageId } from './client-message-id';

/** The endpoints the queue uses: `useChatApi(http)` has them. */
export type MessageQueueApi = Pick<
  ReturnType<typeof useChatApi>,
  | 'getQueue'
  | 'queueMessage'
  | 'updateQueuedMessage'
  | 'removeQueuedMessage'
  | 'sendQueuedMessageNow'
  | 'resumeQueue'
  | 'setQueuedMessageDelivery'
>;

/** What the queue was doing when it failed. */
export type MessageQueueOperation = Extract<
  ChatThreadsOperation,
  'load-queue' | 'queue' | 'edit-queued' | 'remove-queued' | 'send-queued-now' | 'resume-queue' | 'queue-delivery'
>;

/** How often the queue is read while something in it waits to go: the turn's end is the server's to hear. */
export const QUEUE_POLL_MS = 2000;

/**
 * How often the queue is read while it lists only held messages: they go only when someone acts on
 * them, and that may be another page showing the same conversation.
 */
export const QUEUE_HELD_POLL_MS = 10_000;

/** How soon the queue is read again right after a turn ends, and how many times, before the usual interval. */
export const QUEUE_AFTER_TURN_MS = 400;
const QUEUE_AFTER_TURN_READS = 3;

export interface MessageQueueOptions {
  api: MessageQueueApi;
  /** How often the queue is read while a message in it waits to go. Default `QUEUE_POLL_MS`; 0 reads only when following. */
  intervalMs?: number;
  /** How often the queue is read while it lists only held messages. Default `QUEUE_HELD_POLL_MS`; 0 reads them only on events. */
  heldIntervalMs?: number;
  /** Read the queue when the page is shown again or gains focus. Default true (in a browser). */
  readOnPageReturn?: boolean;
  /**
   * How a message queued without a delivery of its own goes while a turn runs, read for every message
   * (from reactive state, `delivery` follows it). Omitted or null: `IntoTurn`.
   */
  delivery?: () => QueuedMessageDelivery | null | undefined;
  /**
   * A listed message went out as a turn this page did not start (and no turn streams here): follow
   * the conversation to show it.
   */
  onDelivered?: () => void;
  /** A request failed; `source` is the refused `ApiResult` or the thrown error. */
  onError?: (operation: MessageQueueOperation, source: unknown) => void;
}

export interface MessageQueue {
  /**
   * The queued messages, in the order they go: the one to send now first, then as written. A message
   * the agent took in is not among them: it is in the conversation.
   */
  items: ComputedRef<readonly QueuedMessageDto[]>;
  /** A turn with a server run is on screen: a message written now waits on the server for it. */
  available: ComputedRef<boolean>;
  /** A turn of the conversation is on screen (what `follow` was last told). */
  running: ComputedRef<boolean>;
  /** How a message queued without a delivery of its own goes (the `delivery` option; `IntoTurn` by default). */
  delivery: ComputedRef<QueuedMessageDelivery>;
  /** Ids whose edit, removal, send-now or change of delivery is on its way. */
  busy: DeepReadonly<Ref<ReadonlySet<string>>>;
  /**
   * The conversation on screen, whether a turn of it runs, and whether that turn has a server run
   * (an external agent's). A new conversation is read at once; a turn that ends makes it read again.
   */
  follow: (threadId: string | null | undefined, running: boolean, serverRun: boolean) => void;
  /**
   * Queues a message in `threadId`, by default the conversation on screen. A caller that awaits something
   * between writing the message and queueing it (reading its files) names the conversation it was written
   * in: the user may open another one meanwhile, and the message must not go there. The list shows it
   * only while that conversation is on screen. Null when there is no conversation or the server refused
   * it (said through `onError`). Without `delivery` it goes the queue's default (`delivery`); without
   * `clientMessageId` it gets a fresh one.
   */
  add: (input: QueueMessageRequestDto, threadId?: string) => Promise<QueuedMessageDto | null>;
  /** New words for a queued message; false when refused (said through `onError`). */
  edit: (id: string, text: string) => Promise<boolean>;
  /** Removes a queued message; false when refused (said through `onError`). */
  remove: (id: string) => Promise<boolean>;
  /**
   * Sends a queued message now: handed to the running agent without stopping anything, or, when the
   * turn cannot take it (`QueuedMessageDto.sendNowStopsTurn`), the server stops the turn and sends it alone.
   * False when refused.
   */
  sendNow: (id: string) => Promise<boolean>;
  /**
   * Changes how a waiting message (`Queued` or `Held`) goes while a turn runs. False when refused (said through
   * `onError`): one already handed over or going out cannot change (409 `AI_QUEUED_MESSAGE_DELIVERING`).
   */
  setDelivery: (id: string, delivery: QueuedMessageDelivery) => Promise<boolean>;
  /**
   * While a turn runs: the first `Queued` message waiting for the turn to end (`AfterTurn`), in the order they
   * go, is switched to go into the turn. Nothing else changes. False when there is none, nothing runs, or the
   * server refused.
   */
  sendNextIntoTurn: () => Promise<boolean>;
  /** How many listed messages are held (they go only when someone acts on them). */
  held: ComputedRef<number>;
  /** A resume is on its way. */
  resuming: ComputedRef<boolean>;
  /**
   * Resumes every held message: they go as one turn in the order written, at once when no turn runs, after
   * the running one otherwise (nothing is stopped). False when refused (said through `onError`).
   */
  resume: () => Promise<boolean>;
  /** Reads the queue now. */
  refresh: () => Promise<void>;
  dispose: () => void;
}

/**
 * The messages that may have gone out as a turn: listed before, gone now, and not taken away by this
 * page. A held one goes only when someone acts on it, so when this page did not, another page showing
 * the same conversation did: sent it (a turn this page did not start) or removed it (following the
 * conversation again then costs one read). One the agent took in is already in the conversation, and
 * its row goes when that turn ends, not as a turn.
 */
export function wentOut(
  before: readonly QueuedMessageDto[],
  after: readonly QueuedMessageDto[],
  removedHere: ReadonlySet<string>,
): string[] {
  const still = new Set(after.map((m) => m.id));
  return before
    .filter((m) => !takenIn(m) && !still.has(m.id) && !removedHere.has(m.id))
    .map((m) => m.id);
}

/** The agent took it in: it is a user message of the conversation, no longer a queued one. */
export function takenIn(item: QueuedMessageDto): boolean {
  return item.state === 'Delivered';
}

/** Whether the user may still edit, remove or send it now: it waits, or is held (not going, not with the agent). */
export function isChangeable(item: QueuedMessageDto): boolean {
  return item.state === 'Queued' || item.state === 'Held';
}

/** How it goes while a turn runs; a row from a server that does not say goes into the turn. */
export function deliveryOf(item: QueuedMessageDto): QueuedMessageDelivery {
  return item.delivery === 'AfterTurn' ? 'AfterTurn' : 'IntoTurn';
}

/** The first message still waiting (`Queued`) for the turn to end, in the order they go; undefined when none does. */
export function nextAfterTurn(items: readonly QueuedMessageDto[]): QueuedMessageDto | undefined {
  return items.find((m) => m.state === 'Queued' && deliveryOf(m) === 'AfterTurn');
}

/** Whether something waits to go by itself, so the queue is read often to see it go (held and taken-in ones do not). */
export function waitsToGo(items: readonly QueuedMessageDto[]): boolean {
  return items.some((m) => m.state !== 'Held' && !takenIn(m));
}

/**
 * What the line under a queued message says about where it stands: `sending` (going out now),
 * `next` (goes next, by itself), `handed` (written to the running agent, which reads it after its
 * current step; it is not in the conversation until the agent takes it in), `stopped` (held: the
 * turn it waited for was stopped), `turn-failed` (held: the turn it waited for, or was handed to,
 * failed or was interrupted), `failed` (held: its turn was refused, its sending interrupted, or the
 * agent did not take it), `waiting` (nothing to say).
 */
export type QueuedLine = 'waiting' | 'next' | 'sending' | 'handed' | 'stopped' | 'turn-failed' | 'failed';

export function queuedLine(item: QueuedMessageDto): QueuedLine {
  if (item.state === 'Delivering') return 'sending';
  if (item.state === 'HandedOver') return 'handed';
  if (item.state === 'Held') {
    if (heldBecauseStopped(item)) return 'stopped';
    return item.failureCode === AiChatErrorCodes.QueuedTurnFailed ? 'turn-failed' : 'failed';
  }
  return item.sendNow ? 'next' : 'waiting';
}

/**
 * A held message whose turn was stopped: the server says so with `AI_QUEUED_TURN_STOPPED`. A held row
 * without any reason is one an older server held for the same cause (it wrote none then).
 */
function heldBecauseStopped(item: QueuedMessageDto): boolean {
  return item.failureCode === AiChatErrorCodes.QueuedTurnStopped || (!item.failure && !item.failureCode);
}

/** The words in `text` as a queued message holds them; null when there are none. */
export function queuedText(text: string): string | null {
  const trimmed = text.trim();
  return trimmed.length > 0 ? trimmed : null;
}

/** The queue refused a change because the message is no longer there (sent, or removed, by another page). */
function isNotFound(result: { code?: number; errorCode?: string | null }): boolean {
  return result.errorCode === AiChatErrorCodes.QueuedMessageNotFound || result.code === 404;
}

/** The order the server sends them in: the one to send now first, then as written. */
function inSendingOrder(items: readonly QueuedMessageDto[]): QueuedMessageDto[] {
  return [...items].sort((a, b) => Number(b.sendNow) - Number(a.sendNow));
}

export function createMessageQueue(options: MessageQueueOptions): MessageQueue {
  const intervalMs = options.intervalMs ?? QUEUE_POLL_MS;
  const heldIntervalMs = options.heldIntervalMs ?? QUEUE_HELD_POLL_MS;
  /** The rows as the server has them, taken-in ones too: their going must not read as a turn that went out. */
  const rows = shallowRef<readonly QueuedMessageDto[]>([]);
  const busy = ref<ReadonlySet<string>>(new Set());
  const isResuming = ref(false);
  const threadId = ref<string | null>(null);
  const isRunning = ref(false);
  const serverRun = ref(false);
  /** The messages this page took away, which did not go out. */
  let removedHere: ReadonlySet<string> = new Set();
  /** A listed message went out while a turn was on screen: follow the conversation once that turn ends. */
  let followOwed = false;
  /** Quick reads left after a turn ended. */
  let quickReads = 0;
  /** Bumped by every read and change, so a slow read cannot land over a newer state. */
  let ticket = 0;
  let timer: ReturnType<typeof setTimeout> | null = null;
  let disposed = false;

  function stopReading(): void {
    if (timer !== null) clearTimeout(timer);
    timer = null;
  }

  function schedule(): void {
    stopReading();
    if (disposed || !threadId.value) return;
    const waiting = waitsToGo(rows.value);
    // Nothing listed (taken-in rows are not): nothing another page could change under the user's eyes.
    if (!waiting && !rows.value.some((m) => !takenIn(m))) return;
    const every = waiting ? intervalMs : heldIntervalMs;
    if (every <= 0) return;
    const delay = quickReads > 0 && waiting ? Math.min(every, QUEUE_AFTER_TURN_MS) : every;
    if (quickReads > 0) quickReads--;
    timer = setTimeout(() => {
      timer = null;
      void refresh();
    }, delay);
  }

  function settle(next: readonly QueuedMessageDto[]): void {
    const gone = wentOut(rows.value, next, removedHere);
    rows.value = inSendingOrder(next);
    schedule();
    if (gone.length === 0) return;
    // A turn is still on screen: the one the server started shows when this page follows the
    // conversation, which it can only do once that turn ends here.
    if (isRunning.value) followOwed = true;
    else deliver();
  }

  /** A turn this page did not start began: follow the conversation (once). */
  function deliver(): void {
    followOwed = false;
    options.onDelivered?.();
  }

  async function refresh(): Promise<void> {
    const id = threadId.value;
    const mine = ++ticket;
    if (!id) {
      stopReading();
      rows.value = [];
      return;
    }
    try {
      const result = await options.api.getQueue(id);
      if (mine !== ticket || id !== threadId.value || disposed) return;
      if (!result.succeeded) {
        options.onError?.('load-queue', result);
        schedule();
        return;
      }
      settle(result.data ?? []);
    } catch (error) {
      if (mine !== ticket || disposed) return;
      options.onError?.('load-queue', error);
      schedule();
    }
  }

  function markBusy(id: string, on: boolean): void {
    const next = new Set(busy.value);
    if (on) next.add(id);
    else next.delete(id);
    busy.value = next;
  }

  /**
   * Replaces one message as the server now has it, where it was (a new one goes last), or takes it off
   * when it went at once.
   */
  function place(id: string, changed: QueuedMessageDto | null): void {
    ticket++;
    const listed = rows.value.some((m) => m.id === id);
    const next = !changed
      ? rows.value.filter((m) => m.id !== id)
      : listed
        ? rows.value.map((m) => (m.id === id ? changed : m))
        : [...rows.value, changed];
    rows.value = inSendingOrder(next);
    schedule();
  }

  function defaultDelivery(): QueuedMessageDelivery {
    return options.delivery?.() === 'AfterTurn' ? 'AfterTurn' : 'IntoTurn';
  }

  /** The request as sent: a client id always, a delivery only when it is `AfterTurn` (the server reads none as `IntoTurn`). */
  function queueRequest(input: QueueMessageRequestDto): QueueMessageRequestDto {
    const { delivery: asked, clientMessageId, ...rest } = input;
    const delivery = asked ?? defaultDelivery();
    return {
      ...rest,
      ...(delivery === 'AfterTurn' ? { delivery } : {}),
      clientMessageId: clientMessageId ?? newClientMessageId(),
    };
  }

  async function add(input: QueueMessageRequestDto, target?: string): Promise<QueuedMessageDto | null> {
    const id = target ?? threadId.value;
    if (!id) return null;
    try {
      const result = await options.api.queueMessage(id, queueRequest(input));
      if (!result.succeeded || !result.data) {
        options.onError?.('queue', result);
        return null;
      }
      const queued = result.data;
      if (id === threadId.value && !disposed) {
        // Went at once (nothing ran): a turn the page did not start, so the conversation is followed.
        if (queued.state === 'Delivering' && !queued.afterRunId) {
          place(queued.id, null);
          if (isRunning.value) followOwed = true;
          else deliver();
        } else {
          place(queued.id, queued);
        }
      }
      return queued;
    } catch (error) {
      options.onError?.('queue', error);
      return null;
    }
  }

  async function edit(messageId: string, text: string): Promise<boolean> {
    const id = threadId.value;
    const words = queuedText(text);
    if (!id || !words) return false;
    markBusy(messageId, true);
    try {
      const result = await options.api.updateQueuedMessage(id, messageId, words);
      if (!result.succeeded || !result.data) {
        options.onError?.('edit-queued', result);
        void refresh();
        return false;
      }
      if (id === threadId.value) place(messageId, result.data);
      return true;
    } catch (error) {
      options.onError?.('edit-queued', error);
      void refresh();
      return false;
    } finally {
      markBusy(messageId, false);
    }
  }

  async function remove(messageId: string): Promise<boolean> {
    const id = threadId.value;
    if (!id) return false;
    removedHere = new Set([...removedHere, messageId]);
    markBusy(messageId, true);
    try {
      const result = await options.api.removeQueuedMessage(id, messageId);
      if (!result.succeeded && isNotFound(result)) {
        // Already gone on the server (another page sent or removed it): what the user wanted is so.
        if (id === threadId.value) place(messageId, null);
        return true;
      }
      if (!result.succeeded) {
        removedHere = new Set([...removedHere].filter((m) => m !== messageId));
        options.onError?.('remove-queued', result);
        void refresh();
        return false;
      }
      if (id === threadId.value) place(messageId, null);
      return true;
    } catch (error) {
      if (isNotFound({ code: (error as { status?: number } | null)?.status })) {
        if (id === threadId.value) place(messageId, null);
        return true;
      }
      removedHere = new Set([...removedHere].filter((m) => m !== messageId));
      options.onError?.('remove-queued', error);
      void refresh();
      return false;
    } finally {
      markBusy(messageId, false);
    }
  }

  async function sendNow(messageId: string): Promise<boolean> {
    const id = threadId.value;
    if (!id) return false;
    markBusy(messageId, true);
    try {
      const result = await options.api.sendQueuedMessageNow(id, messageId);
      if (!result.succeeded || !result.data) {
        options.onError?.('send-queued-now', result);
        void refresh();
        return false;
      }
      if (id === threadId.value) {
        const marked = result.data;
        if (marked.state === 'Delivering') {
          // Went at once (nothing ran): follow the conversation to show it.
          place(messageId, null);
          if (isRunning.value) followOwed = true;
          else deliver();
        } else {
          place(messageId, marked);
        }
      }
      return true;
    } catch (error) {
      options.onError?.('send-queued-now', error);
      void refresh();
      return false;
    } finally {
      markBusy(messageId, false);
    }
  }

  async function setDelivery(messageId: string, delivery: QueuedMessageDelivery): Promise<boolean> {
    const id = threadId.value;
    if (!id) return false;
    markBusy(messageId, true);
    try {
      const result = await options.api.setQueuedMessageDelivery(id, messageId, delivery);
      if (!result.succeeded || !result.data) {
        options.onError?.('queue-delivery', result);
        void refresh();
        return false;
      }
      if (id === threadId.value) place(messageId, result.data);
      return true;
    } catch (error) {
      options.onError?.('queue-delivery', error);
      void refresh();
      return false;
    } finally {
      markBusy(messageId, false);
    }
  }

  async function sendNextIntoTurn(): Promise<boolean> {
    if (!isRunning.value) return false;
    const next = nextAfterTurn(rows.value.filter((m) => !busy.value.has(m.id)));
    return next ? setDelivery(next.id, 'IntoTurn') : false;
  }

  async function resume(): Promise<boolean> {
    const id = threadId.value;
    if (!id || isResuming.value) return false;
    const before = rows.value;
    isResuming.value = true;
    try {
      const result = await options.api.resumeQueue(id);
      if (!result.succeeded) {
        options.onError?.('resume-queue', result);
        void refresh();
        return false;
      }
      if (id === threadId.value && !disposed) {
        ticket++;
        const after = result.data ?? [];
        // Held ones gone from the list went out as a turn this page did not start: follow the conversation.
        const still = new Set(after.map((m) => m.id));
        const went = before.some((m) => m.state === 'Held' && !still.has(m.id));
        rows.value = inSendingOrder(after);
        schedule();
        if (went) {
          if (isRunning.value) followOwed = true;
          else deliver();
        }
      }
      return true;
    } catch (error) {
      options.onError?.('resume-queue', error);
      void refresh();
      return false;
    } finally {
      isResuming.value = false;
    }
  }

  function follow(next: string | null | undefined, running: boolean, run: boolean): void {
    const id = next ?? null;
    const wasRunning = isRunning.value;
    isRunning.value = !!id && running;
    serverRun.value = !!id && running && run;
    if (id !== threadId.value) {
      threadId.value = id;
      listenWhileFollowing();
      ticket++;
      stopReading();
      removedHere = new Set();
      followOwed = false;
      quickReads = 0;
      rows.value = [];
      void refresh();
      return;
    }
    // A turn starts here: what was waiting may have gone with it, or been changed meanwhile elsewhere.
    if (!wasRunning && isRunning.value) {
      void refresh();
      return;
    }
    if (!wasRunning || isRunning.value) return;
    // The turn on screen ended: what waited for it goes now, on the server. A message seen gone
    // while it ran started a turn of its own, which the page follows now.
    quickReads = QUEUE_AFTER_TURN_READS;
    if (followOwed) deliver();
    void refresh();
  }

  /** The page was shown again or gained focus: another page may have changed the queue meanwhile. */
  function onPageReturn(): void {
    if (typeof document !== 'undefined' && document.visibilityState === 'hidden') return;
    if (threadId.value) void refresh();
  }

  /** Listens for the page coming back only while a conversation is followed: a queue never told one adds no listener. */
  let stopListening: (() => void) | null = null;
  function listenWhileFollowing(): void {
    if (disposed || !threadId.value) {
      stopListening?.();
      stopListening = null;
    } else if (!stopListening) {
      stopListening = listenForPageReturn(options.readOnPageReturn ?? true, onPageReturn);
    }
  }

  function dispose(): void {
    disposed = true;
    ticket++;
    stopReading();
    listenWhileFollowing();
  }

  return {
    items: computed(() => rows.value.filter((m) => !takenIn(m))),
    delivery: computed(defaultDelivery),
    available: computed(() => serverRun.value && !!threadId.value),
    running: computed(() => isRunning.value),
    busy: readonly(busy),
    follow,
    add,
    edit,
    remove,
    sendNow,
    setDelivery,
    sendNextIntoTurn,
    held: computed(() => rows.value.filter((m) => m.state === 'Held').length),
    resuming: computed(() => isResuming.value),
    resume,
    refresh,
    dispose,
  };
}

/** Calls `onReturn` when the page is shown again or gains focus; returns the function that stops listening. */
function listenForPageReturn(enabled: boolean, onReturn: () => void): () => void {
  if (!enabled || typeof document === 'undefined' || typeof window === 'undefined') return () => {};
  const onVisibilityChange = () => {
    if (document.visibilityState === 'visible') onReturn();
  };
  document.addEventListener('visibilitychange', onVisibilityChange);
  window.addEventListener('focus', onReturn);
  return () => {
    document.removeEventListener('visibilitychange', onVisibilityChange);
    window.removeEventListener('focus', onReturn);
  };
}
