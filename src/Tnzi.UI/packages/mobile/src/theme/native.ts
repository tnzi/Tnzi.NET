/**
 * Class of a "native island": inside the shell, elements under an element
 * with this class keep the browser's own styles (the engine's resets of
 * `a`, `button`, `input`, ... skip them). Put it around a web control reused
 * from a desktop package. Must equal the class in tools/scope-engine-css.mjs.
 */
export const NATIVE_ISLAND_CLASS = 'tnzi-mobile-native';
