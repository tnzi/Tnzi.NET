/**
 * Global test setup.
 *
 * Icons. Components render `@iconify/vue`'s `Icon` (directly or through
 * `TSvgIcon`), which asks the public Iconify API for any icon that has not
 * been bundled - through happy-dom's `fetch`, from every test file that paints
 * an icon. Those requests are still in flight when vitest tears the environment
 * down; happy-dom aborts them and vitest reports the abort as an unhandled
 * error (a red CI run on 2026-09-04 in the admin package with every test
 * passing). Install an API module that never issues a query: an unbundled icon
 * renders as an empty span, which is exactly what a consumer without network
 * gets, and no test asserts on remote icon data.
 */
import { _api } from '@iconify/vue'

_api.setAPIModule('', {
  prepare: () => [],
  send: () => {},
})

/**
 * `Response.prototype.bytes`. Shiki 4.6 inlines its WASM gzipped and reads it
 * back with `new Response(stream).bytes()`; every browser the package targets
 * has it (Chrome 132, Firefox 128, Safari 18), happy-dom's `Response` does not.
 * Without it each test that reaches the highlighter leaves an unhandled
 * rejection behind and the run goes red with every test passing.
 */
if (typeof Response !== 'undefined' && typeof Response.prototype.bytes !== 'function') {
  Object.defineProperty(Response.prototype, 'bytes', {
    configurable: true,
    writable: true,
    value: async function bytes(this: Response): Promise<Uint8Array> {
      return new Uint8Array(await this.arrayBuffer())
    },
  })
}
