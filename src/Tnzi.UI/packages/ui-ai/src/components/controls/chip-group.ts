import type { ComputedRef, InjectionKey } from 'vue'
import type { ControlSize } from '../../headless/control-config'

/** A chip as its group knows it, for the single-choice group's one tab stop. */
export interface ChipGroupMember {
  value(): string
  disabled(): boolean
  element(): HTMLElement | null
}

/** What a `TChipGroup` tells the chips inside it. */
export interface ChipGroupContext {
  multiple: ComputedRef<boolean>
  size: ComputedRef<ControlSize | undefined>
  disabled: ComputedRef<boolean>
  /**
   * The value of the chip a single-choice group is reached by with Tab: the
   * checked one, or the first that can be pressed when none is. Null in a
   * multiple-choice group, where every chip is its own stop.
   */
  tabStop: ComputedRef<string | null>
  isChecked(value: string): boolean
  toggle(value: string): void
  /** Adds a chip to the group; returns the function that takes it out. */
  register(member: ChipGroupMember): () => void
}

export const CHIP_GROUP_KEY: InjectionKey<ChipGroupContext> = Symbol('tnzi-ai-chip-group')
