import type { ComputedRef, InjectionKey } from 'vue'
import type { ControlSize } from '../../headless/control-config'

/** What a `TChipGroup` tells the chips inside it. */
export interface ChipGroupContext {
  multiple: ComputedRef<boolean>
  size: ComputedRef<ControlSize | undefined>
  disabled: ComputedRef<boolean>
  isSelected(value: string): boolean
  toggle(value: string): void
}

export const CHIP_GROUP_KEY: InjectionKey<ChipGroupContext> = Symbol('tnzi-ai-chip-group')
