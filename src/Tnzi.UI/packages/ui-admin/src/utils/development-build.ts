/**
 * Whether the application runs as a development build.
 *
 * Read from `process.env.NODE_ENV` as the application's bundler replaces it.
 * Not `import.meta.env.DEV`: this package's own library build replaces
 * `import.meta.env` with its production values, so a check written that way
 * is always false in `dist`, which is what applications run. A page whose
 * bundler leaves `process` undefined counts as development only on a local
 * host (localhost, 127.0.0.1, ::1).
 */
declare const process: { env: { NODE_ENV?: string } }

const LOCAL_HOSTS = new Set(['localhost', '127.0.0.1', '[::1]', '::1'])

export function isDevelopmentBuild(): boolean {
  try {
    return process.env.NODE_ENV !== 'production'
  } catch {
    const host = typeof location === 'undefined' ? '' : location.hostname
    return LOCAL_HOSTS.has(host)
  }
}
