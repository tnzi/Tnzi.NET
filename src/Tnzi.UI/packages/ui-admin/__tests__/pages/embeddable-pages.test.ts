import { describe, it, expect } from 'vitest'
import { readFileSync, readdirSync, statSync } from 'node:fs'
import { join, relative } from 'node:path'

/**
 * Framework pages can be embedded in a host page (a tab of a settings screen
 * with `:show-header="false"`). Vue only passes such attributes on by itself
 * when the page has ONE root node; a page that renders its overlays beside the
 * page component (several roots) has to say where they go. Otherwise the host's
 * `show-header="false"` is dropped and the embedded page draws a second header.
 *
 * Rule: a page under `src/pages/` with several root nodes declares
 * `inheritAttrs: false` and binds `$attrs` on its page component. Roots joined by
 * `v-if` / `v-else-if` / `v-else` count as one.
 */

const PAGES = join(__dirname, '../../src/pages')
/** Components under pages/ that are overlays or fragments, not embeddable pages. */
const NOT_PAGES = new Set([
  'chat/components/BroadcastDialog.vue',
  'storage/components/TFilePreviewModal.vue',
  'ai/workflows/WorkflowVersionsDrawer.vue',
])

function vueFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const p = join(dir, name)
    if (statSync(p).isDirectory()) return vueFiles(p)
    return p.endsWith('.vue') ? [p] : []
  })
}

/** Top-level element lines of the template (two-space indent), comments excluded. */
function rootElements(source: string): string[] {
  const start = source.indexOf('<template>')
  const end = source.lastIndexOf('</template>')
  if (start < 0 || end < 0) return []
  const body = source.slice(start + '<template>'.length, end).replace(/<!--[\s\S]*?-->/g, '')
  const roots: string[] = []
  const lines = body.split('\n')
  for (let i = 0; i < lines.length; i++) {
    if (!/^ {2}<[A-Za-z]/.test(lines[i])) continue
    // The opening tag may run over several lines; read up to its end.
    let tag = lines[i]
    for (let j = i + 1; j < lines.length && !/>/.test(tag); j++) tag += ` ${lines[j]}`
    roots.push(tag)
  }
  return roots
}

function independentRoots(roots: string[]): string[] {
  return roots.filter((tag) => !/\sv-else(-if)?[\s=>]/.test(tag))
}

const multiRootPages = vueFiles(PAGES)
  .map((file) => ({ file, rel: relative(PAGES, file).replace(/\\/g, '/') }))
  .filter(({ rel }) => !NOT_PAGES.has(rel))
  .map(({ file, rel }) => ({ rel, source: readFileSync(file, 'utf8') }))
  .filter(({ source }) => independentRoots(rootElements(source)).length > 1)

describe('embeddable framework pages', () => {
  it('finds the multi-root pages (the scan works)', () => {
    expect(multiRootPages.map((p) => p.rel)).toContain('identity/OidcClients.vue')
  })

  it.each(multiRootPages.map((p) => [p.rel, p.source] as const))(
    '★ %s passes the host\'s attributes to its page component',
    (_rel, source) => {
      expect(source).toMatch(/inheritAttrs:\s*false/)
      expect(source).toMatch(/v-bind="\$attrs"/)
    },
  )
})
