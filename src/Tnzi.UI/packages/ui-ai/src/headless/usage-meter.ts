/**
 * Which usage a conversation is metered on, and what the composer says about it.
 *
 * A conversation runs on one of three things, and only that one's limits are
 * worth a word above the composer:
 *   - `platform`: the deployment's own credentials. Its per-user windows
 *     (`/usage-limits/me`, `useAiUsage`) apply.
 *   - `subscription`: the user's own subscription behind an external CLI. The
 *     CLI reports the subscription's window (`CliRateLimitReading`); the
 *     platform's windows say nothing about it.
 *   - `ownKey`: the user's own API key, with a monthly spending cap they set.
 *
 * Without a meter (or with `platform`) the composer behaves as it always did.
 */
import { ref, type Ref } from 'vue';
import { CliRateLimitStatus, type CliRateLimitReading } from '@tnzi/core/services/ai';
import { isResetAhead } from './usage-limits';

/** The conversation runs on the deployment's credentials. */
export interface PlatformUsageMeter {
  kind: 'platform';
}

/** The conversation runs on the user's own subscription (an external CLI signed in as them). */
export interface SubscriptionUsageMeter {
  kind: 'subscription';
  /** The subscription's latest window reading; null before the CLI reported one. */
  reading?: CliRateLimitReading | null;
}

/** The conversation runs on the user's own API key. */
export interface OwnKeyUsageMeter {
  kind: 'ownKey';
  /** Spent on the key this month, in USD. */
  spentUsd: number | null;
  /** The monthly cap the user set, in USD; null = no cap (nothing to warn about). */
  limitUsd: number | null;
  /** When the month's spending resets (ISO). Null = at the start of the next calendar month, local time. */
  resetsAt?: string | null;
}

/** What a conversation's usage is metered on (`TChatApp` `meter`). */
export type ChatUsageMeter = PlatformUsageMeter | SubscriptionUsageMeter | OwnKeyUsageMeter;

/** Share of the monthly cap at which an own key is worth a word. */
export const OWN_KEY_WARNING_SHARE = 0.9;

/** A notice about the conversation's own meter (not the platform's windows). */
export interface MeterNotice {
  kind: 'subscription' | 'ownKey';
  /** `limit`: at it. `warning`: close to it. */
  tone: 'limit' | 'warning';
  /** When it resets (ISO); null when not known. */
  resetsAt: string | null;
  /** `subscription`: which window (`five_hour`, `seven_day`, ...). */
  rateLimitType: string | null;
  /** `ownKey`: share of the cap used, 0-100. */
  usedPercent: number | null;
  spentUsd: number | null;
  limitUsd: number | null;
  /** Identifies this notice within its reset period: a dismissal is remembered under it. */
  key: string;
  /** Until when a dismissal of it holds (ms since epoch): its reset, or the end of the period when that is not known. */
  dismissUntil: number;
}

/** Whether the platform's usage windows speak for this conversation. */
export function platformMeterApplies(meter: ChatUsageMeter | null | undefined): boolean {
  return !meter || meter.kind === 'platform';
}

/** Without a reset time, a dismissed subscription notice stays away this long. */
const SUBSCRIPTION_FALLBACK_MS = 5 * 60 * 60 * 1000;

/** The notice the conversation's own meter calls for right now, or null. Null for `platform` (see `useAiUsage`). */
export function resolveMeterNotice(meter: ChatUsageMeter | null | undefined, now: Date = new Date()): MeterNotice | null {
  if (!meter) return null;
  if (meter.kind === 'subscription') return subscriptionNotice(meter, now);
  if (meter.kind === 'ownKey') return ownKeyNotice(meter, now);
  return null;
}

function subscriptionNotice(meter: SubscriptionUsageMeter, now: Date): MeterNotice | null {
  const reading = meter.reading;
  if (!reading) return null;
  const tone = reading.status === CliRateLimitStatus.Rejected
    ? 'limit'
    : reading.status === CliRateLimitStatus.Warning ? 'warning' : null;
  if (!tone) return null;

  const resetsAt = validDate(reading.resetsAt);
  // A reading whose window has already reset no longer says anything.
  if (resetsAt && !isResetAhead(resetsAt, now)) return null;

  const rateLimitType = reading.rateLimitType ?? null;
  return {
    kind: 'subscription',
    tone,
    resetsAt,
    rateLimitType,
    usedPercent: null,
    spentUsd: null,
    limitUsd: null,
    key: `subscription|${tone}|${rateLimitType ?? ''}|${resetsAt ?? ''}`,
    dismissUntil: resetsAt ? new Date(resetsAt).getTime() : now.getTime() + SUBSCRIPTION_FALLBACK_MS,
  };
}

function ownKeyNotice(meter: OwnKeyUsageMeter, now: Date): MeterNotice | null {
  const { spentUsd, limitUsd } = meter;
  if (typeof spentUsd !== 'number' || !Number.isFinite(spentUsd)) return null;
  if (typeof limitUsd !== 'number' || !Number.isFinite(limitUsd) || limitUsd <= 0) return null;
  const share = spentUsd / limitUsd;
  if (share < OWN_KEY_WARNING_SHARE) return null;

  const tone = share >= 1 ? 'limit' : 'warning';
  const resetsAt = validDate(meter.resetsAt);
  const until = resetsAt ? new Date(resetsAt).getTime() : startOfNextMonth(now).getTime();
  return {
    kind: 'ownKey',
    tone,
    resetsAt,
    rateLimitType: null,
    usedPercent: Math.min(100, Math.round(share * 100)),
    spentUsd,
    limitUsd,
    key: `ownKey|${tone}|${resetsAt ?? monthLabel(now)}`,
    dismissUntil: until,
  };
}

function validDate(value: string | null | undefined): string | null {
  return typeof value === 'string' && value && !Number.isNaN(new Date(value).getTime()) ? value : null;
}

function startOfNextMonth(now: Date): Date {
  return new Date(now.getFullYear(), now.getMonth() + 1, 1);
}

function monthLabel(now: Date): string {
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`;
}

/** Where dismissed meter notices are remembered, so a reload does not bring one back within its period. */
export const USAGE_NOTICE_DISMISSALS_STORAGE_KEY = 'tnzi-ai:usage-notice-dismissals';

export interface UsageNoticeDismissals {
  /** Dismissed notice keys and until when (ms since epoch) each holds. */
  readonly entries: Ref<Record<string, number>>;
  isDismissed: (notice: Pick<MeterNotice, 'key'>, now?: Date) => boolean;
  dismiss: (notice: Pick<MeterNotice, 'key' | 'dismissUntil'>, now?: Date) => void;
}

/**
 * Dismissed meter notices, kept in `storage` (default `localStorage`) until each
 * one's reset. Entries past their reset are dropped on the next write. Without
 * a usable storage they last for the page.
 */
export function useUsageNoticeDismissals(storage: Storage | null = defaultStorage()): UsageNoticeDismissals {
  const entries = ref<Record<string, number>>(read(storage));

  function isDismissed(notice: Pick<MeterNotice, 'key'>, now: Date = new Date()): boolean {
    const until = entries.value[notice.key];
    return typeof until === 'number' && until > now.getTime();
  }

  function dismiss(notice: Pick<MeterNotice, 'key' | 'dismissUntil'>, now: Date = new Date()): void {
    const at = now.getTime();
    const kept = Object.fromEntries(Object.entries(entries.value).filter(([, until]) => until > at));
    entries.value = { ...kept, [notice.key]: notice.dismissUntil };
    write(storage, entries.value);
  }

  return { entries, isDismissed, dismiss };
}

function defaultStorage(): Storage | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null;
  }
}

function read(storage: Storage | null): Record<string, number> {
  if (!storage) return {};
  try {
    const parsed: unknown = JSON.parse(storage.getItem(USAGE_NOTICE_DISMISSALS_STORAGE_KEY) ?? '{}');
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return {};
    return Object.fromEntries(
      Object.entries(parsed as Record<string, unknown>).filter(
        (entry): entry is [string, number] => typeof entry[1] === 'number' && Number.isFinite(entry[1]),
      ),
    );
  } catch {
    return {};
  }
}

function write(storage: Storage | null, entries: Record<string, number>): void {
  if (!storage) return;
  try {
    storage.setItem(USAGE_NOTICE_DISMISSALS_STORAGE_KEY, JSON.stringify(entries));
  } catch {
    // Storage full or blocked: the dismissal still holds for this page.
  }
}
