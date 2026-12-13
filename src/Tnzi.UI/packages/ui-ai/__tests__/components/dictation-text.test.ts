import { describe, expect, it } from 'vitest';
import { joinDictated, placeDictation } from '../../src/components/chat/dictation-text';

describe('joinDictated', () => {
  it('puts one space between words of space-separated languages', () => {
    expect(joinDictated('Hello', 'world')).toBe('Hello world');
    expect(joinDictated('Hello ', 'world')).toBe('Hello world');
    expect(joinDictated('Hello', ' world')).toBe('Hello world');
  });

  it('puts no space next to CJK text', () => {
    expect(joinDictated('你好', '世界')).toBe('你好世界');
    expect(joinDictated('Hello', '世界')).toBe('Hello世界');
    expect(joinDictated('你好。', 'OK')).toBe('你好。OK');
  });

  it('adds nothing to an empty side', () => {
    expect(joinDictated('', 'x')).toBe('x');
    expect(joinDictated('x', '')).toBe('x');
  });
});

describe('placeDictation', () => {
  it('inserts at the caret where dictation started', () => {
    const anchor = { text: 'Please the report', start: 7, end: 7 };
    expect(placeDictation(anchor.text, anchor, 'review')).toEqual({ text: 'Please review the report', caret: 13 });
  });

  it('appends to the end when the caret was there', () => {
    const anchor = { text: 'Note:', start: 5, end: 5 };
    expect(placeDictation(anchor.text, anchor, 'call Sam')).toEqual({ text: 'Note: call Sam', caret: 14 });
  });

  it('replaces a selection, as typing would', () => {
    const anchor = { text: 'Send it to Bob today', start: 11, end: 14 };
    expect(placeDictation(anchor.text, anchor, 'Alice').text).toBe('Send it to Alice today');
  });

  it('keeps edits made during the recording: same place if the text before it is still there', () => {
    const anchor = { text: 'Dear team', start: 4, end: 4 };
    // The user typed at the end meanwhile.
    expect(placeDictation('Dear team, hi', anchor, 'whole').text).toBe('Dear whole team, hi');
  });

  it('keeps edits made during the recording: at the end when the text before it changed', () => {
    const anchor = { text: 'abc def', start: 3, end: 3 };
    expect(placeDictation('xyz def', anchor, 'words').text).toBe('xyz def words');
  });

  it('leaves the text alone for an empty transcript', () => {
    const anchor = { text: 'abc', start: 1, end: 1 };
    expect(placeDictation('abc', anchor, '  ').text).toBe('abc');
  });
});
