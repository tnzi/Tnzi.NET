import { describe, expect, it } from 'vitest';
import { createSilenceDetector, rmsLevelDb } from '../../src/headless/voice-silence';

/** Feed `level` every 50 ms from `from` to `to` (exclusive). Returns the time reached. */
function feed(detector: ReturnType<typeof createSilenceDetector>, level: number | null, from: number, to: number): number {
  let t = from;
  for (; t < to; t += 50) detector.sample(level, t);
  return t;
}

describe('rmsLevelDb', () => {
  it('is 0 dBFS for a full-scale square wave and -Infinity for silence', () => {
    expect(rmsLevelDb([1, -1, 1, -1])).toBeCloseTo(0);
    expect(rmsLevelDb([0, 0, 0])).toBe(-Infinity);
    expect(rmsLevelDb([])).toBe(-Infinity);
  });

  it('is about -20 dBFS at a tenth of full scale', () => {
    expect(rmsLevelDb([0.1, -0.1, 0.1, -0.1])).toBeCloseTo(-20);
  });
});

describe('createSilenceDetector', () => {
  it('counts silence on the wall clock from the start', () => {
    const d = createSilenceDetector(1000);
    feed(d, -70, 1000, 3000);
    expect(d.silentFor(3000)).toBe(2000);
  });

  it('treats speech well above the room as speech and resets the silence', () => {
    const d = createSilenceDetector(0);
    let t = feed(d, -60, 0, 1000); // the room
    t = feed(d, -30, t, t + 500); // someone speaks
    expect(d.silentFor(t)).toBeLessThanOrEqual(50);
    t = feed(d, -60, t, t + 2000);
    expect(d.silentFor(t)).toBeGreaterThanOrEqual(1950);
  });

  it('ignores a single loud sample (a click)', () => {
    const d = createSilenceDetector(0);
    let t = feed(d, -60, 0, 1000);
    expect(d.sample(-20, t)).toBe(false);
    t += 50;
    t = feed(d, -60, t, t + 100);
    expect(d.silentFor(t)).toBe(t);
  });

  it('adapts to a louder room: a fan that comes on becomes the new quiet', () => {
    const d = createSilenceDetector(0);
    let t = feed(d, -65, 0, 1000);
    // The fan: 15 dB louder, steady. At first it reads as speech...
    t = feed(d, -50, t, t + 30_000);
    // ...but the floor rises to it, and after that it is silence again.
    const before = d.silentFor(t);
    t = feed(d, -50, t, t + 10_000);
    expect(d.silentFor(t)).toBeGreaterThanOrEqual(before + 9_950);
    expect(d.noiseFloorDb).toBeCloseTo(-50, 0);
  });

  it('never counts digital silence or a muted input as speech', () => {
    const d = createSilenceDetector(0);
    const t = feed(d, -Infinity, 0, 2000);
    expect(d.silentFor(t)).toBe(2000);
    expect(d.noiseFloorDb).toBe(-100);
  });

  it('counts a stalled stream (no fresh audio) as silence', () => {
    const d = createSilenceDetector(0);
    let t = feed(d, -60, 0, 500);
    t = feed(d, -30, t, t + 500);
    const spokeAt = t;
    t = feed(d, null, t, t + 5000);
    expect(d.silentFor(t)).toBeGreaterThanOrEqual(t - spokeAt - 50);
  });

  it('counts silence even when no samples arrive at all (a throttled timer)', () => {
    const d = createSilenceDetector(0);
    expect(d.silentFor(60_000)).toBe(60_000);
  });

  it('reset() starts the silence again from now', () => {
    const d = createSilenceDetector(0);
    feed(d, -70, 0, 10_000);
    d.reset(10_000);
    expect(d.silentFor(12_000)).toBe(2000);
  });
});
