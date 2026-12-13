import { describe, expect, it } from 'vitest';
import {
  USAGE_DANGER_SHARE,
  USAGE_STATUS_PRESSURE,
  USAGE_WARNING_SHARE,
  rankUsageSource,
  rankUsageSources,
  usageTone,
  type UsageSource,
} from '../../src/headless/usage-indicator';

describe('usage indicator ranking', () => {
  it('warns from 80 % and is in danger from 90 %', () => {
    expect(usageTone(0)).toBe('accent');
    expect(usageTone(USAGE_WARNING_SHARE - 0.001)).toBe('accent');
    expect(usageTone(USAGE_WARNING_SHARE)).toBe('warning');
    expect(usageTone(0.85)).toBe('warning');
    expect(usageTone(USAGE_DANGER_SHARE)).toBe('danger');
    expect(usageTone(1)).toBe('danger');
  });

  it('clamps a share to 0..1 and prefers it over a status', () => {
    expect(rankUsageSource({ id: 'a', name: 'A', share: 1.04 })!.pressure).toBe(1);
    expect(rankUsageSource({ id: 'a', name: 'A', share: -0.2 })!.pressure).toBe(0);
    const both = rankUsageSource({ id: 'a', name: 'A', share: 0.3, status: 'exhausted' })!;
    expect(both).toMatchObject({ pressure: 0.3, measured: true, status: null, tone: 'accent' });
  });

  it('places a status-only source on the same scale: ok none, near the warning line, exhausted full', () => {
    expect(USAGE_STATUS_PRESSURE).toEqual({ ok: 0, near: 0.8, exhausted: 1 });
    expect(rankUsageSource({ id: 's', name: 'S', status: 'ok' })).toMatchObject({ pressure: 0, tone: 'accent', measured: false, status: 'ok' });
    expect(rankUsageSource({ id: 's', name: 'S', status: 'near' })).toMatchObject({ pressure: 0.8, tone: 'warning' });
    expect(rankUsageSource({ id: 's', name: 'S', status: 'exhausted' })).toMatchObject({ pressure: 1, tone: 'danger' });
  });

  it('leaves out a source with neither a share nor a status', () => {
    expect(rankUsageSource({ id: 'x', name: 'X' })).toBeNull();
    expect(rankUsageSource({ id: 'x', name: 'X', share: Number.NaN, status: null })).toBeNull();
    expect(rankUsageSource({ id: 'x', name: 'X', status: 'bogus' as never })).toBeNull();
    expect(rankUsageSources([{ id: 'x', name: 'X' }])).toEqual([]);
    expect(rankUsageSources(null)).toEqual([]);
    expect(rankUsageSources(undefined)).toEqual([]);
  });

  it('orders status-only sources among measured ones by their place on the scale', () => {
    const sources: UsageSource[] = [
      { id: 'weekly', name: 'Weekly', share: 0.4 },
      { id: 'sub-ok', name: 'Sub OK', status: 'ok' },
      { id: 'session', name: '5-hour', share: 0.85 },
      { id: 'sub-near', name: 'Sub near', status: 'near' },
      { id: 'sub-out', name: 'Sub out', status: 'exhausted' },
    ];
    expect(rankUsageSources(sources).map((r) => r.source.id)).toEqual(['sub-out', 'session', 'sub-near', 'weekly', 'sub-ok']);
  });

  it('breaks ties by a measured share first, then the sooner reset, then the order given', () => {
    const sources: UsageSource[] = [
      { id: 'near', name: 'Near', status: 'near', resetsAt: '2026-01-01T00:00:00Z' },
      { id: 'late', name: 'Late', share: 0.8, resetsAt: '2026-01-03T00:00:00Z' },
      { id: 'soon', name: 'Soon', share: 0.8, resetsAt: '2026-01-02T00:00:00Z' },
      { id: 'unknown', name: 'Unknown', share: 0.8, resetsAt: 'not a date' },
      { id: 'none', name: 'None', share: 0.8 },
    ];
    expect(rankUsageSources(sources).map((r) => r.source.id)).toEqual(['soon', 'late', 'unknown', 'none', 'near']);
  });

  it('does not change the array it was given', () => {
    const sources: UsageSource[] = [
      { id: 'a', name: 'A', share: 0.1 },
      { id: 'b', name: 'B', share: 0.9 },
    ];
    rankUsageSources(sources);
    expect(sources.map((s) => s.id)).toEqual(['a', 'b']);
  });
});
