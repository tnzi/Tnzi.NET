/**
 * Runs the built stylesheets through `postcss-hover-media-feature`, a PostCSS
 * plugin apps put in their own Vite config, and prints how long each took.
 *
 * A child process of `__tests__/conventions/hover-media-consumers.test.ts`,
 * which gives it a time limit: the plugin's failure mode is a synchronous
 * endless loop, which no timer inside the same process can stop.
 *
 *   node hover-media-consumer.mjs <file.css>...
 */
import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'

/* PostCSS is Vite's own dependency; reached through Vite, as a consumer's build does. */
const require = createRequire(import.meta.url)
const postcss = createRequire(require.resolve('vite'))('postcss')
const hoverMediaFeature = require('postcss-hover-media-feature')

for (const file of process.argv.slice(2)) {
  const started = Date.now()
  await postcss([hoverMediaFeature()]).process(readFileSync(file, 'utf8'), { from: file })
  console.log(`${file}\t${Date.now() - started}`)
}
