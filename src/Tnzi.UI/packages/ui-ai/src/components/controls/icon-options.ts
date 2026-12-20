/** An icon `TIconPicker` offers: its iconify name and the name a screen reader and the tooltip give it. */
export interface IconPickerOption {
  readonly value: string
  readonly label: string
}

/** The name an icon gets when the page gives none: its iconify name without the set, in words ("folder open"). */
export function iconLabelOf(icon: string): string {
  const name = icon.includes(':') ? icon.slice(icon.indexOf(':') + 1) : icon
  return name.replace(/[-_]+/g, ' ').trim()
}

/** The options as `{ value, label }`, each icon once (the first time it is given). */
export function iconOptionsOf(icons: readonly (string | IconPickerOption)[]): IconPickerOption[] {
  const seen = new Set<string>()
  const options: IconPickerOption[] = []
  for (const icon of icons) {
    const option = typeof icon === 'string' ? { value: icon, label: iconLabelOf(icon) } : icon
    if (!option.value || seen.has(option.value)) continue
    seen.add(option.value)
    options.push(option)
  }
  return options
}
