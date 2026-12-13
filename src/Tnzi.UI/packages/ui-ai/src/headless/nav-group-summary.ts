/**
 * What a collapsed sidebar group shows on its heading in place of its items'
 * badges (`TSidebarNav`): their counts added up, or a dot when one of them is
 * not a number ("New"), in the most urgent tone among them.
 *
 * Imports nothing.
 */

/** The tone of a nav badge: unset is the quiet grey count. */
export type NavSummaryTone = 'danger' | 'warning' | undefined;

export interface NavBadgeLike {
  readonly badge?: string | number;
  readonly badgeTone?: 'danger' | 'warning';
}

export interface NavGroupSummary {
  /** The counts added up, or `null` for a dot. */
  readonly count: number | null;
  readonly tone: NavSummaryTone;
}

const TONE_RANK = { danger: 2, warning: 1 } as const;

/** The summary of a group's badges, or `null` when no item has one. */
export function summarizeNavBadges(items: readonly NavBadgeLike[]): NavGroupSummary | null {
  let any = false;
  let count: number | null = 0;
  let tone: NavSummaryTone;
  for (const item of items) {
    const badge = item.badge;
    if (badge == null || badge === '' || badge === 0) continue;
    any = true;
    const numeric = typeof badge === 'number' ? badge : /^\d+$/.test(badge.trim()) ? Number(badge) : Number.NaN;
    if (count !== null) count = Number.isFinite(numeric) ? count + numeric : null;
    if (item.badgeTone && (!tone || TONE_RANK[item.badgeTone] > TONE_RANK[tone])) tone = item.badgeTone;
  }
  return any ? { count, tone } : null;
}

/** A count as a badge shows it: `99+` past 99. */
export function formatNavCount(count: number): string {
  return count > 99 ? '99+' : String(count);
}

/**
 * Which groups are collapsed, kept under a storage key as `{ [groupId]: boolean }`.
 * A missing key or unreadable storage gives an empty map; writing fails silently
 * (private browsing, a full quota), since the state is a convenience.
 */
export function readCollapsedGroups(key: string | null | undefined): Record<string, boolean> {
  if (!key || typeof localStorage === 'undefined') return {};
  try {
    const raw = localStorage.getItem(key);
    if (!raw) return {};
    const parsed: unknown = JSON.parse(raw);
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) return {};
    return Object.fromEntries(Object.entries(parsed).filter((entry): entry is [string, boolean] => typeof entry[1] === 'boolean'));
  } catch {
    return {};
  }
}

export function writeCollapsedGroups(key: string | null | undefined, state: Readonly<Record<string, boolean>>): void {
  if (!key || typeof localStorage === 'undefined') return;
  try {
    localStorage.setItem(key, JSON.stringify(state));
  } catch {
    /* Storage refused (private mode, quota): the state lives on in memory. */
  }
}
