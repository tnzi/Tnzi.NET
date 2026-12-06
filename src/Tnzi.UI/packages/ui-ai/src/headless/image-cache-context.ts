/**
 * The image cache of a subtree: every `TImage` under `provideImageCache(cache)`
 * loads through it (see `image-cache.ts`).
 */
import { provide, type InjectionKey } from 'vue'
import type { ImageCache } from './image-cache'

export const IMAGE_CACHE_KEY: InjectionKey<ImageCache> = Symbol('tnzi-ai-image-cache')

/** Gives the `TImage`s of this component's subtree the cache (call in `setup`). */
export function provideImageCache(cache: ImageCache): void {
  provide(IMAGE_CACHE_KEY, cache)
}
