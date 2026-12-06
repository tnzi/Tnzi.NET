/** Data shapes taken by the built-in components. */

/** One entry of a `TMobileActions` group. */
export interface MobileAction {
  text: string;
  /** Any value to tell actions apart in `select`. */
  value?: unknown;
  color?: string;
  bold?: boolean;
  disabled?: boolean;
  /** A caption above the group's buttons rather than a button. */
  label?: boolean;
}

/** One option of a `TMobileSelect`. */
export interface MobileSelectOption {
  label: string;
  value: string | number;
  disabled?: boolean;
}

/** One pill of a `TMobileChips`. */
export interface MobileChipOption {
  label: string;
  value: string | number;
  /** A number after the label (how many there are). */
  count?: number;
  disabled?: boolean;
}

/** One option of a `TMobileSegmented`. */
export interface MobileSegmentedOption {
  label: string;
  value: string | number;
  disabled?: boolean;
}
