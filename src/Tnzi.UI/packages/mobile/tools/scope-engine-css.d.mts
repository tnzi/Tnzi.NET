import type { Plugin } from 'postcss';
export const ROOT_SCOPE: string;
export const NATIVE_ISLAND_CLASS: string;
export function splitCompounds(selector: string): Array<{ combinator: string | null; compound: string }>;
export function scopeSelector(selector: string): string | null;
declare function scopeEngineCss(options?: { include?: (file: string | undefined) => boolean }): Plugin;
export default scopeEngineCss;
