/**
 * The entries of a pager (`TPager`): the page numbers to show around the
 * current one, with gaps ("…") where pages are left out. The first and last
 * pages always show; `siblings` pages either side of the current one.
 *
 * Imports nothing.
 */

export type PagerEntry = { readonly kind: 'page'; readonly page: number } | { readonly kind: 'gap'; readonly key: 'start' | 'end' }

export function pageCountOf(total: number, pageSize: number): number {
  if (!Number.isFinite(total) || total <= 0 || !Number.isFinite(pageSize) || pageSize <= 0) return 1
  return Math.ceil(total / pageSize)
}

export function clampPage(page: number, count: number): number {
  if (!Number.isFinite(page)) return 1
  return Math.min(Math.max(1, Math.round(page)), Math.max(1, count))
}

export function pagerEntries(current: number, count: number, siblings = 1): readonly PagerEntry[] {
  const pages = Math.max(1, Math.floor(count))
  const page = clampPage(current, pages)
  const around = Math.max(0, Math.floor(siblings))
  /* First, last, the current one and its siblings, and two slots for gaps: when
     everything fits in that many, show every page. */
  const slots = around * 2 + 5
  if (pages <= slots) return Array.from({ length: pages }, (_, i) => ({ kind: 'page', page: i + 1 }))

  let start = Math.max(2, page - around)
  let end = Math.min(pages - 1, page + around)
  /* Near an end, keep the same number of entries by showing more on the other side. */
  if (page - around <= 3) {
    start = 2
    end = slots - 2
  } else if (page + around >= pages - 2) {
    start = pages - (slots - 3)
    end = pages - 1
  }
  const entries: PagerEntry[] = [{ kind: 'page', page: 1 }]
  if (start > 2) entries.push({ kind: 'gap', key: 'start' })
  for (let p = start; p <= end; p += 1) entries.push({ kind: 'page', page: p })
  if (end < pages - 1) entries.push({ kind: 'gap', key: 'end' })
  entries.push({ kind: 'page', page: pages })
  return entries
}

/** The rows a page shows, 1-based: `{ from: 21, to: 40 }` of `total`. */
export function pageRange(page: number, pageSize: number, total: number): { from: number; to: number } {
  if (total <= 0) return { from: 0, to: 0 }
  const from = (page - 1) * pageSize + 1
  return { from: Math.min(from, total), to: Math.min(page * pageSize, total) }
}
