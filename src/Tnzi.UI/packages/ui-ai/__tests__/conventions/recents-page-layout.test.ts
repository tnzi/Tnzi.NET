// @vitest-environment node
/**
 * Convention gate: the Recents page is a content page like the others in
 * `TChatApp`, read from its source because happy-dom does no layout.
 *
 * - It is built on `TContentPage` at the `default` width, with the view switch
 *   (`TSegmented`) in `#start` and the search and New chat in `#end`.
 * - No heading of its own drawn in the display (serif) face, and no page
 *   column of its own (`max-width`): the width is the tier's.
 * - The rows are `TListItem`s in a `TList`; more loads through `TListFooter`;
 *   the checked rows get a `TSelectionBar`.
 */
import { describe, it, expect } from 'vitest';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';

const pkgRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const sfc = readFileSync(resolve(pkgRoot, 'src/components/chat/TRecentsPage.vue'), 'utf8');
const template = /<template>([\s\S]*)<\/template>\s*<style/.exec(sfc)?.[1] ?? '';
const css = (/<style[^>]*>([\s\S]*?)<\/style>/.exec(sfc)?.[1] ?? '').replace(/\/\*[\s\S]*?\*\//g, '');

describe('Recents page as a content page', () => {
  it('is a TContentPage at the default width with the standard toolbar', () => {
    expect(template).toMatch(/<TContentPage[^>]*width="default"/);
    expect(template).toMatch(/<template #start[^>]*>\s*<TSegmented/);
    expect(template).toMatch(/<template #end[^>]*>\s*<TToolbarSearch/);
  });

  it('draws no heading and no column of its own', () => {
    expect(template).not.toMatch(/<h1/);
    expect(css).not.toMatch(/font-display/);
    expect(css).not.toMatch(/max-width/);
  });

  it('lists with TList / TListItem, loads more with TListFooter, acts on checked rows with TSelectionBar', () => {
    for (const piece of ['<TList ', '<TListItem', '<TListFooter', '<TSelectionBar']) expect(template).toContain(piece);
  });
});
