/** Which catalogue serves a language tag; its own module so a plugin can use it without the English catalogue. */

/**
 * The catalogue key that serves `locale`: the tag itself, then the tag with its last subtags
 * dropped (`zh-Hans-CN` → `zh-Hans` → `zh`), then any catalogue of the same language (`zh-TW` is
 * served by `zh-CN` rather than by English). Case-insensitive, `_` read as `-`. Null when no
 * catalogue is of that language.
 */
export function matchAiLocale(locale: string, available: readonly string[]): string | null {
  const normalize = (tag: string) => tag.trim().replace(/_/g, '-').toLowerCase();
  const byNormal = new Map(available.map((key) => [normalize(key), key]));
  const parts = normalize(locale).split('-').filter(Boolean);
  for (let length = parts.length; length > 0; length--) {
    const found = byNormal.get(parts.slice(0, length).join('-'));
    if (found) return found;
  }
  const language = parts[0];
  if (!language) return null;
  return available.find((key) => normalize(key).split('-')[0] === language) ?? null;
}
