/**
 * What an agent waits for in a conversation (a build to finish, a reply on a ticket) until an event
 * wakes it or a deadline passes: the event, what it concerns, the time left, and once over, how it
 * ended. The model comes from whoever knows the wait (the application); `TWaitingCard` renders it
 * and takes its words from the dictionary (`AiLocaleMessages.waiting`).
 */
import { formatApprovalCountdown, secondsLeft } from './approval-card';

/**
 * `waiting`: still waiting. `event`: the event came and woke it. `deadline`: the deadline came and woke
 * it. `cancelled`: the user (or the application) called it off. `expired`: the deadline passed and the
 * agent gave up.
 */
export type WaitingStatus = 'waiting' | 'event' | 'deadline' | 'cancelled' | 'expired';

/** What the wait concerns ("PR #42", "Ticket SUP-118"): a link with `href`, opened the page's way with `open`. */
export interface WaitingSubject {
  label: string;
  href?: string | null;
  /** A plain click calls it instead of following `href`; a modified click on a link is left to the browser. */
  open?: (() => void) | null;
}

export interface WaitingCardModel {
  /** Unique among the cards on screen. */
  key: string;
  /** What the agent waits for, in a few words ("Waiting for the build to finish"). */
  event: string;
  subject?: WaitingSubject | null;
  /** ISO time the wait ends at without the event; none waits indefinitely. */
  deadlineAt?: string | null;
  /** What the deadline does: wakes the agent (default) or ends the wait without it (`expire`). */
  onDeadline?: 'wake' | 'expire';
  status: WaitingStatus;
}

/** The words of a waiting card. Placeholders: `{time}`, `{hours}`, `{minutes}`, `{days}`. */
export interface WaitingCardLabels {
  /** `{time}` left before the deadline wakes the agent. */
  wakesIn: string;
  /** `{time}` left before the agent stops waiting. */
  givesUpIn: string;
  /** The deadline has come, the outcome is not in yet. */
  due: string;
  /** `{hours}` and `{minutes}`. */
  hours: string;
  /** `{days}` and `{hours}`. */
  days: string;
  woken: string;
  wokenAtDeadline: string;
  cancelled: string;
  expired: string;
}

const MINUTE = 60;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

const fill = (template: string, values: Readonly<Record<string, string>>) =>
  template.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? values[key]! : match));

/** A time left that reads at a glance: `m:ss` under an hour, then hours and minutes, then days and hours. */
export function formatWaitLeft(seconds: number, labels: Pick<WaitingCardLabels, 'hours' | 'days'>): string {
  const whole = Math.max(0, Math.floor(seconds));
  if (whole < HOUR) return formatApprovalCountdown(whole);
  if (whole < DAY) {
    return fill(labels.hours, { hours: String(Math.floor(whole / HOUR)), minutes: String(Math.floor((whole % HOUR) / MINUTE)) });
  }
  return fill(labels.days, { days: String(Math.floor(whole / DAY)), hours: String(Math.floor((whole % DAY) / HOUR)) });
}

/** Whether the wait is over: no countdown and no cancel any more. */
export function isWaitOver(status: WaitingStatus): boolean {
  return status !== 'waiting';
}

/**
 * The line under the event while waiting: the time left before the deadline wakes the agent or ends
 * the wait, or `due` once it has come; null with no deadline (or one that cannot be read).
 */
export function waitingCountdownText(model: Pick<WaitingCardModel, 'deadlineAt' | 'onDeadline'>, nowMs: number, labels: WaitingCardLabels): string | null {
  if (!model.deadlineAt || Number.isNaN(Date.parse(model.deadlineAt))) return null;
  const left = secondsLeft(model.deadlineAt, nowMs);
  if (left === 0) return labels.due;
  return fill(model.onDeadline === 'expire' ? labels.givesUpIn : labels.wakesIn, { time: formatWaitLeft(left, labels) });
}

export type WaitingTone = 'waiting' | 'done' | 'muted';

/** How the card reads for its status: the state line (null while waiting), its icon and tone. */
export function waitingState(status: WaitingStatus, labels: WaitingCardLabels): { text: string | null; icon: string; tone: WaitingTone } {
  switch (status) {
    case 'event':
      return { text: labels.woken, icon: 'lucide:circle-check', tone: 'done' };
    case 'deadline':
      return { text: labels.wokenAtDeadline, icon: 'lucide:clock', tone: 'done' };
    case 'cancelled':
      return { text: labels.cancelled, icon: 'lucide:circle-slash', tone: 'muted' };
    case 'expired':
      return { text: labels.expired, icon: 'lucide:ban', tone: 'muted' };
    default:
      return { text: null, icon: 'lucide:hourglass', tone: 'waiting' };
  }
}
