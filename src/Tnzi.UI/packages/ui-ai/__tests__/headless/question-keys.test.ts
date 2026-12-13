import { describe, expect, it } from 'vitest';
import { cycle, isEditableTarget, questionKeyAction } from '../../src/headless/question-keys';

const key = (k: string, over: Partial<KeyboardEvent> = {}) =>
  ({ key: k, repeat: false, ctrlKey: false, metaKey: false, altKey: false, shiftKey: false, isComposing: false, keyCode: 0, ...over }) as KeyboardEvent;
const onCard = { ownBox: false, editable: false };
const ready = { options: 3, last: false, armed: true };

describe('questionKeyAction', () => {
  it('1 to 9 pick the option with that number, when there is one and the card is armed', () => {
    expect(questionKeyAction(key('2'), onCard, ready)).toEqual({ type: 'pick', option: 1 });
    expect(questionKeyAction(key('4'), onCard, ready)).toBeNull();
    expect(questionKeyAction(key('0'), onCard, ready)).toBeNull();
    expect(questionKeyAction(key('1'), onCard, { ...ready, armed: false })).toBeNull();
    expect(questionKeyAction(key('a'), onCard, ready)).toBeNull();
  });

  it('arrows change question and move among the answers; Enter sends only on the last; Escape folds', () => {
    expect(questionKeyAction(key('ArrowLeft'), onCard, ready)).toEqual({ type: 'question', delta: -1 });
    expect(questionKeyAction(key('ArrowRight'), onCard, ready)).toEqual({ type: 'question', delta: 1 });
    expect(questionKeyAction(key('ArrowDown'), onCard, ready)).toEqual({ type: 'focus', delta: 1 });
    expect(questionKeyAction(key('Enter'), onCard, ready)).toBeNull();
    expect(questionKeyAction(key('Enter'), onCard, { ...ready, last: true })).toEqual({ type: 'submit' });
    expect(questionKeyAction(key('Escape'), onCard, ready)).toEqual({ type: 'fold' });
  });

  it('an input method composing, a repeated key, a modifier, another editable element: nothing', () => {
    for (const over of [{ isComposing: true }, { keyCode: 229 }, { repeat: true }, { ctrlKey: true }, { metaKey: true }, { altKey: true }]) {
      expect(questionKeyAction(key('1', over), onCard, ready)).toBeNull();
    }
    expect(questionKeyAction(key('1'), { ownBox: false, editable: true }, ready)).toBeNull();
  });

  it('in the "Other" box digits are text; ↑ at its start and ↓ at its end leave it', () => {
    const own = { ownBox: true, editable: false, atStart: false, atEnd: false };
    expect(questionKeyAction(key('1'), own, ready)).toBeNull();
    expect(questionKeyAction(key('ArrowUp'), own, ready)).toBeNull();
    expect(questionKeyAction(key('ArrowUp'), { ...own, atStart: true }, ready)).toEqual({ type: 'focus', delta: -1 });
    expect(questionKeyAction(key('ArrowDown'), { ...own, atEnd: true }, ready)).toEqual({ type: 'focus', delta: 1 });
    expect(questionKeyAction(key('Enter', { shiftKey: true }), own, ready)).toBeNull();
    expect(questionKeyAction(key('Enter'), own, ready)).toEqual({ type: 'question', delta: 1 });
  });
});

describe('helpers', () => {
  it('cycle goes round both ways', () => {
    expect(cycle(2, 1, 3)).toBe(0);
    expect(cycle(0, -1, 3)).toBe(2);
  });

  it('radios are not editable; text inputs and textareas are', () => {
    const radio = document.createElement('input');
    radio.type = 'radio';
    expect(isEditableTarget(radio)).toBe(false);
    expect(isEditableTarget(document.createElement('textarea'))).toBe(true);
    expect(isEditableTarget(document.createElement('input'))).toBe(true);
    expect(isEditableTarget(null)).toBe(false);
  });
});
