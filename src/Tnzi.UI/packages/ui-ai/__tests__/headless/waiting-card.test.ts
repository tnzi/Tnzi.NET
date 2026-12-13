import { describe, expect, it } from 'vitest';
import { formatWaitLeft, isWaitOver, waitingCountdownText, waitingState, type WaitingCardLabels } from '../../src/headless/waiting-card';

const LABELS: WaitingCardLabels = {
  wakesIn: 'Wakes up in {time}',
  givesUpIn: 'Stops waiting in {time}',
  due: 'Deadline reached',
  hours: '{hours}h {minutes}m',
  days: '{days}d {hours}h',
  woken: 'Woken',
  wokenAtDeadline: 'Woken at the deadline',
  cancelled: 'Cancelled',
  expired: 'Expired',
};

const NOW = Date.parse('2026-12-12T10:00:00Z');
const at = (seconds: number) => new Date(NOW + seconds * 1000).toISOString();

describe('formatWaitLeft', () => {
  it('m:ss under an hour, hours and minutes under a day, then days and hours', () => {
    expect(formatWaitLeft(0, LABELS)).toBe('0:00');
    expect(formatWaitLeft(59 * 60 + 59, LABELS)).toBe('59:59');
    expect(formatWaitLeft(3600, LABELS)).toBe('1h 0m');
    expect(formatWaitLeft(2 * 3600 + 13 * 60 + 40, LABELS)).toBe('2h 13m');
    expect(formatWaitLeft(86400 + 5 * 3600 + 59, LABELS)).toBe('1d 5h');
    expect(formatWaitLeft(-5, LABELS)).toBe('0:00');
  });
});

describe('waitingCountdownText', () => {
  it('counts down to a wake by default, to giving up with onDeadline expire', () => {
    expect(waitingCountdownText({ deadlineAt: at(90) }, NOW, LABELS)).toBe('Wakes up in 1:30');
    expect(waitingCountdownText({ deadlineAt: at(7200), onDeadline: 'expire' }, NOW, LABELS)).toBe('Stops waiting in 2h 0m');
  });

  it('says due once the deadline came, nothing without a readable deadline', () => {
    expect(waitingCountdownText({ deadlineAt: at(-1) }, NOW, LABELS)).toBe('Deadline reached');
    expect(waitingCountdownText({ deadlineAt: null }, NOW, LABELS)).toBeNull();
    expect(waitingCountdownText({ deadlineAt: 'soon' }, NOW, LABELS)).toBeNull();
  });
});

describe('waitingState', () => {
  it('no state line while waiting; one per way it ended', () => {
    expect(waitingState('waiting', LABELS)).toEqual({ text: null, icon: 'lucide:hourglass', tone: 'waiting' });
    expect(waitingState('event', LABELS)).toMatchObject({ text: 'Woken', tone: 'done' });
    expect(waitingState('deadline', LABELS)).toMatchObject({ text: 'Woken at the deadline', tone: 'done' });
    expect(waitingState('cancelled', LABELS)).toMatchObject({ text: 'Cancelled', tone: 'muted' });
    expect(waitingState('expired', LABELS)).toMatchObject({ text: 'Expired', tone: 'muted' });
  });

  it('only waiting is not over', () => {
    expect(isWaitOver('waiting')).toBe(false);
    for (const status of ['event', 'deadline', 'cancelled', 'expired'] as const) expect(isWaitOver(status)).toBe(true);
  });
});
