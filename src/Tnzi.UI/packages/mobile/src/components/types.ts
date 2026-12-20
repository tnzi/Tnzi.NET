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
  /**
   * A colour mark before the label: a category colour by name (`'green'`,
   * following light and dark) or any CSS colour.
   */
  color?: string;
  disabled?: boolean;
}

/** Tone of a count or word badge: the primary colour, red, or grey. */
/**
 * A row badge's look: `accent` (the primary colour), `danger`, `neutral` (a
 * grey pill), `quiet` (the number alone in the row's muted colour, no pill:
 * for counts of little importance).
 */
export type MobileBadgeTone = 'accent' | 'danger' | 'neutral' | 'quiet';

/** One option of a `TMobileSegmented`. */
export interface MobileSegmentedOption {
  label: string;
  value: string | number;
  /**
   * Iconify name (`lucide:list`) drawn before the label, as `TSegmented` options take on
   * the desktop. 16 px with 5 px to the label by default (`--tnzi-mobile-segmented-icon-size`,
   * `--tnzi-mobile-segmented-icon-gap`). The icon is decoration: the label still names the option.
   */
  icon?: string;
  disabled?: boolean;
  /** A small mark in the option's top-right corner (something new behind it). */
  dot?: boolean;
}

/** Role of a `TMobileButton`: its colours come from `--tnzi-mobile-button-<variant>-*`. */
export type MobileButtonVariant = 'primary' | 'secondary' | 'danger';

/** Height of a `TMobileButton` (32 / 44 / 50 px by default; `small` keeps a 44 px touch target). */
export type MobileButtonSize = 'small' | 'medium' | 'large';

/** One colour of a `TMobileSwatchPicker`. */
export interface MobileSwatchOption {
  value: string;
  /** The colour's name: the swatch's accessible name ("Teal"). */
  label: string;
  /** A category colour name (`'teal'`, following light and dark) or any CSS colour. */
  color: string;
  /** The check mark's colour; by default white or dark ink, whichever reads on a category colour, else `--tnzi-mobile-on-color`. */
  checkColor?: string;
  disabled?: boolean;
}

/** What a `TMobileDateTimeRow` edits. */
export type MobileDateTimeType = 'date' | 'time' | 'datetime';

/** Tone of a `TMobileProgress` fill: `accent` for ordinary progress, `warning` near a limit, `danger` at it. */
export type MobileProgressTone = 'accent' | 'warning' | 'danger';
