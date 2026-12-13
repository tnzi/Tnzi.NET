/**
 * Answering the agent's questions from the keyboard, and what a question card remembers while the
 * page is open.
 *
 * Keys (`questionKeyAction`): 1 to 9 pick the Nth option of the question in view; ←/→ change
 * question; ↑/↓ move among the options and the "Other" box, round and round; Enter on the last
 * question sends; Escape folds the card. Nothing is done for a key pressed while an input method
 * composes, one the keyboard repeats, one with Ctrl, Cmd or Alt, or one aimed at another editable
 * element (the "Other" box itself takes digits and arrows as text, except ↑ at its start and ↓ at
 * its end, which leave it). A card ignores digits for a moment after it appears, so the keys of a
 * sentence being typed when it came up pick nothing.
 *
 * Memory (`questionCardMemory`): the picks and the question in view, per card key, for as long as
 * the page lives, so a card left (another conversation opened) and come back to is as it was.
 */
import { isImeComposing } from '@tnzi/core/utils';
import type { QuestionPick } from './interaction-card';

/** How long after a single choice the card moves on to the next question. */
export const QUESTION_ADVANCE_MS = 200;

/** How long after a card appears its digits pick nothing (the tail of a sentence being typed). */
export const QUESTION_ARM_MS = 400;

export type QuestionKeyAction =
  | { type: 'pick'; option: number }
  | { type: 'question'; delta: -1 | 1 }
  | { type: 'focus'; delta: -1 | 1 }
  | { type: 'submit' }
  | { type: 'fold' }
  | null;

/** What the key is aimed at, as far as the card cares. */
export interface QuestionKeyTarget {
  /** The "Other" box of this card. */
  ownBox: boolean;
  /** Another editable element (an input, a textarea, contenteditable) that is not the "Other" box. */
  editable: boolean;
  /** In the "Other" box: the caret is at its very start / end with nothing selected. */
  atStart?: boolean;
  atEnd?: boolean;
}

export interface QuestionKeyContext {
  /** How many options the question in view has (the "Other" choice not counted). */
  options: number;
  /** The question in view is the last one. */
  last: boolean;
  /** The card is armed (it appeared long enough ago for digits to count). */
  armed: boolean;
}

type KeyLike = Pick<KeyboardEvent, 'key' | 'repeat' | 'ctrlKey' | 'metaKey' | 'altKey' | 'shiftKey' | 'isComposing' | 'keyCode'>;

/** The card's action for a key, or null to leave the key alone. */
export function questionKeyAction(event: KeyLike, target: QuestionKeyTarget, context: QuestionKeyContext): QuestionKeyAction {
  if (isImeComposing(event) || event.repeat || event.ctrlKey || event.metaKey || event.altKey) return null;
  if (target.editable) return null;

  if (target.ownBox) {
    if (event.key === 'Escape') return { type: 'fold' };
    if (event.key === 'ArrowUp' && target.atStart) return { type: 'focus', delta: -1 };
    if (event.key === 'ArrowDown' && target.atEnd) return { type: 'focus', delta: 1 };
    if (event.key === 'Enter' && !event.shiftKey) return context.last ? { type: 'submit' } : { type: 'question', delta: 1 };
    return null;
  }

  switch (event.key) {
    case 'ArrowLeft':
      return { type: 'question', delta: -1 };
    case 'ArrowRight':
      return { type: 'question', delta: 1 };
    case 'ArrowUp':
      return { type: 'focus', delta: -1 };
    case 'ArrowDown':
      return { type: 'focus', delta: 1 };
    case 'Escape':
      return { type: 'fold' };
    case 'Enter':
      return context.last && !event.shiftKey ? { type: 'submit' } : null;
    default:
      break;
  }
  if (/^[1-9]$/.test(event.key)) {
    const option = Number(event.key) - 1;
    return context.armed && option < context.options ? { type: 'pick', option } : null;
  }
  return null;
}

/** The next place among `count` (the options, then the "Other" box), going round. */
export function cycle(current: number, delta: number, count: number): number {
  if (count <= 0) return 0;
  return (((current + delta) % count) + count) % count;
}

/** Whether a key event's target is an editable element. */
export function isEditableTarget(target: EventTarget | null): boolean {
  if (!target || typeof (target as HTMLElement).tagName !== 'string') return false;
  const element = target as HTMLElement;
  if (element.isContentEditable) return true;
  if (element.tagName === 'TEXTAREA' || element.tagName === 'SELECT') return true;
  if (element.tagName !== 'INPUT') return false;
  const type = (element as HTMLInputElement).type;
  return !['checkbox', 'radio', 'button', 'submit', 'reset', 'range', 'color', 'file'].includes(type);
}

/** What a question card remembers while the page lives. */
export interface QuestionCardState {
  picks: readonly QuestionPick[];
  /** The question in view. */
  index: number;
  /** Folded to one line by Escape. */
  folded: boolean;
}

const memory = new Map<string, QuestionCardState>();

/** The page's memory of question cards, by card key. */
export const questionCardMemory = {
  get(key: string): QuestionCardState | undefined {
    return memory.get(key);
  },
  set(key: string, state: QuestionCardState): void {
    memory.set(key, state);
  },
  /** Forget a card (answered, gone). */
  delete(key: string): void {
    memory.delete(key);
  },
  /** Forget every card. */
  clear(): void {
    memory.clear();
  },
  /** Whether a card is folded. */
  folded(key: string): boolean {
    return memory.get(key)?.folded ?? false;
  },
};
