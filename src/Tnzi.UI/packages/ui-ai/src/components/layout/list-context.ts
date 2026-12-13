import type { ComputedRef, InjectionKey } from 'vue';

/**
 * The least height of a `TList`'s rows: the row-height tier of that name
 * (`--tnzi-ai-row-height-sm` / `-md` / `-lg`, 32 / 40 / 52 by default). A row
 * with a line of description is taller than `sm` and `md` (52).
 */
export type ListSize = 'sm' | 'md' | 'lg';

export const LIST_SIZE_KEY: InjectionKey<ComputedRef<ListSize>> = Symbol('tnzi-ai-list-size');

/**
 * The rows' hover actions (`TListItem`'s `#actions`) in one column: each row
 * reports how wide its actions are, and every row reserves the widest, so what
 * sits before them (a time, a tag, a switch) ends at the same x on every row,
 * whether a row has two actions, one or none.
 */
export interface ListActionsColumn {
  /** The widest row's actions (px); 0 while no row has any. */
  readonly width: ComputedRef<number>;
  /** Report a row's actions width; `null` when the row goes or has none. */
  report(row: symbol, width: number | null): void;
}

export const LIST_ACTIONS_KEY: InjectionKey<ListActionsColumn> = Symbol('tnzi-ai-list-actions');
