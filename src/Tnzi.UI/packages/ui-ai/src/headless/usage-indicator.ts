/**
 * Which usage limit is tightest, across every limit the user is under: the
 * platform's own windows (5-hour, weekly) and each subscription account's
 * window. `TUsageIndicator` draws the tightest one as a ring and lists them all.
 *
 * Every source is put on one scale, its pressure from 0 (nothing used) to 1
 * (at the limit), so sources of different kinds can be ordered and coloured
 * by the same rule. A source with a share uses it; a source that only says
 * how it stands (a subscription window reports no percentage) is placed by
 * its status (`USAGE_STATUS_PRESSURE`).
 */

/** How a limit stands when no share is known: well within it, close to it, or at it. */
export type UsageSourceStatus = 'ok' | 'near' | 'exhausted';

/**
 * One limit the user is under, as the consumer read it.
 *
 * Give `share` when the limit reports how much of it is used; give `status`
 * when it only reports how it stands. With both, `share` wins. A source with
 * neither is not a limit and is left out.
 */
export interface UsageSource {
  /** Stable id, unique among the sources. */
  readonly id: string;
  /** What the user calls it: "5-hour window", "Weekly", "Claude Max". */
  readonly name: string;
  /** Share of the limit used, 0..1. A little over 1 is read as 1 (the turn that crossed it was allowed to finish). */
  readonly share?: number | null;
  /**
   * How the limit stands, for a source without a share. On the shared scale
   * `ok` counts as no pressure (0), `near` as the start of the warning band
   * (`USAGE_WARNING_SHARE`, 0.8) and `exhausted` as at the limit (1, danger).
   */
  readonly status?: UsageSourceStatus | null;
  /** When the window resets (ISO 8601); null or absent when not known. */
  readonly resetsAt?: string | null;
}

/** The colour a pressure is drawn in: the `TProgress` tones. */
export type UsageTone = 'accent' | 'warning' | 'danger';

/** From this share on, a limit is drawn in the warning colour. */
export const USAGE_WARNING_SHARE = 0.8;
/** From this share on, a limit is drawn in the danger colour. */
export const USAGE_DANGER_SHARE = 0.9;

/** Where a status-only source sits on the shared 0..1 scale. */
export const USAGE_STATUS_PRESSURE: Readonly<Record<UsageSourceStatus, number>> = Object.freeze({
  ok: 0,
  near: USAGE_WARNING_SHARE,
  exhausted: 1,
});

/** A source placed on the shared scale. */
export interface RankedUsageSource {
  readonly source: UsageSource;
  /** 0..1: the share, clamped, or the status's place on the scale. */
  readonly pressure: number;
  readonly tone: UsageTone;
  /** True when `pressure` is a measured share, false when it comes from `status`. */
  readonly measured: boolean;
  /** The status a status-only source reported; null for a measured one. */
  readonly status: UsageSourceStatus | null;
}

function isStatus(value: unknown): value is UsageSourceStatus {
  return value === 'ok' || value === 'near' || value === 'exhausted';
}

/** The tone for a pressure: warning from 80 %, danger from 90 %. */
export function usageTone(pressure: number): UsageTone {
  if (pressure >= USAGE_DANGER_SHARE) return 'danger';
  if (pressure >= USAGE_WARNING_SHARE) return 'warning';
  return 'accent';
}

/** A source on the shared scale, or null when it has neither a usable share nor a status. */
export function rankUsageSource(source: UsageSource): RankedUsageSource | null {
  const share = source.share;
  if (typeof share === 'number' && Number.isFinite(share)) {
    const pressure = Math.min(1, Math.max(0, share));
    return { source, pressure, tone: usageTone(pressure), measured: true, status: null };
  }
  if (isStatus(source.status)) {
    const pressure = USAGE_STATUS_PRESSURE[source.status];
    return { source, pressure, tone: usageTone(pressure), measured: false, status: source.status };
  }
  return null;
}

function resetTime(source: UsageSource): number {
  if (!source.resetsAt) return Number.POSITIVE_INFINITY;
  const at = new Date(source.resetsAt).getTime();
  return Number.isNaN(at) ? Number.POSITIVE_INFINITY : at;
}

/**
 * The sources that are limits, tightest first. Ties go to a measured share
 * over a status (it is the more exact reading), then to the sooner reset,
 * then to the order given.
 */
export function rankUsageSources(sources: readonly UsageSource[] | null | undefined): RankedUsageSource[] {
  if (!sources?.length) return [];
  return sources
    .map((source, index) => ({ ranked: rankUsageSource(source), index }))
    .filter((entry): entry is { ranked: RankedUsageSource; index: number } => entry.ranked !== null)
    .sort((a, b) => {
      if (a.ranked.pressure !== b.ranked.pressure) return b.ranked.pressure - a.ranked.pressure;
      if (a.ranked.measured !== b.ranked.measured) return a.ranked.measured ? -1 : 1;
      const resetA = resetTime(a.ranked.source);
      const resetB = resetTime(b.ranked.source);
      if (resetA !== resetB) return resetA < resetB ? -1 : 1;
      return a.index - b.index;
    })
    .map((entry) => entry.ranked);
}
