import { describe, it, expect } from 'vitest';
import {
  platformMeterApplies,
  resolveMeterNotice,
  useUsageNoticeDismissals,
  USAGE_NOTICE_DISMISSALS_STORAGE_KEY,
} from '../../src/headless/usage-meter';

const NOW = new Date('2026-12-11T22:00:00Z');
const RESET = '2026-12-12T03:00:00Z';

function memoryStorage(initial: Record<string, string> = {}): Storage {
  const data = new Map(Object.entries(initial));
  return {
    get length() { return data.size; },
    clear: () => data.clear(),
    getItem: (k: string) => data.get(k) ?? null,
    key: (i: number) => [...data.keys()][i] ?? null,
    removeItem: (k: string) => { data.delete(k); },
    setItem: (k: string, v: string) => { data.set(k, v); },
  };
}

describe('platformMeterApplies', () => {
  it('holds without a meter and for platform, not for a subscription or an own key', () => {
    expect(platformMeterApplies(null)).toBe(true);
    expect(platformMeterApplies(undefined)).toBe(true);
    expect(platformMeterApplies({ kind: 'platform' })).toBe(true);
    expect(platformMeterApplies({ kind: 'subscription' })).toBe(false);
    expect(platformMeterApplies({ kind: 'ownKey', spentUsd: 1, limitUsd: 10 })).toBe(false);
  });
});

describe('resolveMeterNotice: subscription', () => {
  const sub = (status: string, resetsAt: string | null = RESET) =>
    resolveMeterNotice({ kind: 'subscription', reading: { status, rateLimitType: 'five_hour', resetsAt } }, NOW);

  it('says nothing while the subscription is fine, or before a reading', () => {
    expect(sub('allowed')).toBeNull();
    expect(resolveMeterNotice({ kind: 'subscription' }, NOW)).toBeNull();
    expect(resolveMeterNotice({ kind: 'subscription', reading: null }, NOW)).toBeNull();
  });

  it('warns when close to the limit, with the reset', () => {
    const notice = sub('allowed_warning')!;
    expect(notice.kind).toBe('subscription');
    expect(notice.tone).toBe('warning');
    expect(notice.resetsAt).toBe(RESET);
    expect(notice.rateLimitType).toBe('five_hour');
    expect(notice.dismissUntil).toBe(new Date(RESET).getTime());
  });

  it('a rejected reading is a limit', () => {
    expect(sub('rejected')!.tone).toBe('limit');
  });

  it('a reading whose window already reset says nothing', () => {
    expect(sub('allowed_warning', '2026-12-11T21:00:00Z')).toBeNull();
  });

  it('a reading without a reset is held back for a while once dismissed', () => {
    const notice = sub('allowed_warning', null)!;
    expect(notice.resetsAt).toBeNull();
    expect(notice.dismissUntil).toBeGreaterThan(NOW.getTime());
  });

  it('the next period, or a limit after a warning, is a different notice', () => {
    expect(sub('allowed_warning')!.key).not.toBe(sub('allowed_warning', '2026-12-12T08:00:00Z')!.key);
    expect(sub('allowed_warning')!.key).not.toBe(sub('rejected')!.key);
  });
});

describe('resolveMeterNotice: own key', () => {
  const key = (spentUsd: number | null, limitUsd: number | null, resetsAt?: string) =>
    resolveMeterNotice({ kind: 'ownKey', spentUsd, limitUsd, resetsAt }, NOW);

  it('stays quiet under 90% of the cap, and without a cap', () => {
    expect(key(89.9, 100)).toBeNull();
    expect(key(500, null)).toBeNull();
    expect(key(null, 100)).toBeNull();
    expect(key(5, 0)).toBeNull();
  });

  it('warns at 90%', () => {
    const notice = key(90, 100)!;
    expect(notice.tone).toBe('warning');
    expect(notice.usedPercent).toBe(90);
    expect(notice.spentUsd).toBe(90);
    expect(notice.limitUsd).toBe(100);
  });

  it('at the cap it is a limit', () => {
    const notice = key(120, 100)!;
    expect(notice.tone).toBe('limit');
    expect(notice.usedPercent).toBe(100);
  });

  it('a dismissal holds until the next month without a reset, until the reset with one', () => {
    expect(key(95, 100)!.dismissUntil).toBe(new Date(2027, 0, 1).getTime());
    expect(key(95, 100, '2026-12-15T00:00:00Z')!.dismissUntil).toBe(new Date('2026-12-15T00:00:00Z').getTime());
  });
});

describe('resolveMeterNotice: platform', () => {
  it('leaves the platform to its own figures', () => {
    expect(resolveMeterNotice({ kind: 'platform' }, NOW)).toBeNull();
    expect(resolveMeterNotice(null, NOW)).toBeNull();
  });
});

describe('useUsageNoticeDismissals', () => {
  const notice = { key: 'subscription|warning|five_hour|' + RESET, dismissUntil: new Date(RESET).getTime() };

  it('a dismissed notice stays away until its reset, and across a reload', () => {
    const storage = memoryStorage();
    const first = useUsageNoticeDismissals(storage);
    expect(first.isDismissed(notice, NOW)).toBe(false);
    first.dismiss(notice, NOW);
    expect(first.isDismissed(notice, NOW)).toBe(true);

    const reloaded = useUsageNoticeDismissals(storage);
    expect(reloaded.isDismissed(notice, NOW)).toBe(true);
    expect(reloaded.isDismissed(notice, new Date(RESET))).toBe(false);
  });

  it('drops entries past their reset on the next write', () => {
    const storage = memoryStorage({ [USAGE_NOTICE_DISMISSALS_STORAGE_KEY]: JSON.stringify({ old: NOW.getTime() - 1 }) });
    const dismissals = useUsageNoticeDismissals(storage);
    dismissals.dismiss(notice, NOW);
    expect(Object.keys(JSON.parse(storage.getItem(USAGE_NOTICE_DISMISSALS_STORAGE_KEY)!))).toEqual([notice.key]);
  });

  it('ignores unreadable storage and works for the page without one', () => {
    const broken = useUsageNoticeDismissals(memoryStorage({ [USAGE_NOTICE_DISMISSALS_STORAGE_KEY]: '{not json' }));
    expect(broken.entries.value).toEqual({});
    const none = useUsageNoticeDismissals(null);
    none.dismiss(notice, NOW);
    expect(none.isDismissed(notice, NOW)).toBe(true);
  });
});
