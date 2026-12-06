<script setup lang="ts">
/**
 * TImage - a picture in a box: a project's logo, a story's image, a slide of a
 * `TCarousel`.
 *
 * With an image cache in scope (`provideImageCache`, or the `cache` prop), the
 * address is loaded through it: with the signed-in session, a few at a time,
 * shared with every other `TImage` of the same address, its object URL held
 * while this one is mounted and given back when it goes (`createImageCache`).
 * The load starts when the box comes near the viewport (`lazy`, 300px ahead),
 * not when the page mounts. Without a cache, or for a `data:` / `blob:`
 * address, it is a plain `<img>` (`loading="lazy"` when `lazy`).
 *
 * The picture fills the box: `fit` is how (`cover` by default: cropped, no
 * bars; `contain` shows it whole), `position` the point kept in view when it
 * is cropped (a focus point, `'50% 20%'` keeps the top of a portrait).
 * `ratio` gives the box its shape before the picture arrives (`'16 / 9'`, a
 * number); without it the box is as its container makes it.
 *
 * While it loads the box shows the quiet fill (`#placeholder` replaces it); a
 * picture that cannot be had shows an image icon (`#error` replaces it). `alt`
 * is required: `''` for a picture that only decorates.
 */
import { computed, inject, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { IMAGE_CACHE_KEY } from '../../headless/image-cache-context'
import type { ImageCache, ImageHandle } from '../../headless/image-cache'

/** Ahead of the viewport by this much, a lazy picture starts loading. */
const LAZY_MARGIN = '300px'

const props = withDefaults(
  defineProps<{
    src?: string | null
    alt: string
    fit?: 'cover' | 'contain' | 'fill' | 'none' | 'scale-down'
    /** The focus point kept in view when cropped (CSS `object-position`). */
    position?: string
    /** The box's shape before the picture arrives (`'16 / 9'`, `1`). */
    ratio?: string | number
    /** Load only near the viewport. Default true. */
    lazy?: boolean
    /** A cache other than the one in scope; `null` for none. */
    cache?: ImageCache | null
  }>(),
  { src: null, fit: 'cover', position: '50% 50%', ratio: undefined, lazy: true, cache: undefined },
)

const emit = defineEmits<{ load: []; error: [] }>()

const scoped = inject(IMAGE_CACHE_KEY, null)
const cache = computed(() => (props.cache === undefined ? scoped : props.cache))
const direct = computed(() => !cache.value || !props.src || /^(data|blob):/i.test(props.src))

const root = ref<HTMLElement | null>(null)
const near = ref(!props.lazy)
const url = ref<string | null>(null)
const failed = ref(false)
const loaded = ref(false)

let handle: ImageHandle | null = null
let seq = 0
function releaseHandle(): void {
  handle?.release()
  handle = null
}

async function resolve(): Promise<void> {
  const current = ++seq
  releaseHandle()
  url.value = null
  failed.value = false
  loaded.value = false
  if (!props.src) {
    failed.value = true
    return
  }
  if (direct.value) {
    url.value = props.src
    return
  }
  if (!near.value) return
  const held = cache.value!.acquire(props.src)
  handle = held
  const got = await held.url
  if (current !== seq) return
  url.value = got
  failed.value = got === null
  if (got === null) emit('error')
}

/* Cleared (sign-out): the URL is gone; what shows is the error state until the address changes. */
let unsubscribe: (() => void) | null = null
watch(
  cache,
  (now) => {
    unsubscribe?.()
    unsubscribe = now?.onClear(() => {
      seq++
      handle = null
      url.value = null
      failed.value = true
    }) ?? null
  },
  { immediate: true },
)

watch([() => props.src, cache, near], () => void resolve(), { immediate: true })

let observer: IntersectionObserver | null = null
onMounted(() => {
  if (near.value) return
  if (typeof IntersectionObserver === 'undefined' || !root.value) {
    near.value = true
    return
  }
  observer = new IntersectionObserver(
    (records) => {
      if (records.some((record) => record.isIntersecting)) {
        near.value = true
        observer?.disconnect()
        observer = null
      }
    },
    { rootMargin: LAZY_MARGIN },
  )
  observer.observe(root.value)
})

onBeforeUnmount(() => {
  observer?.disconnect()
  unsubscribe?.()
  seq++
  releaseHandle()
})

function onLoad(): void {
  loaded.value = true
  emit('load')
}
function onError(): void {
  failed.value = true
  emit('error')
}

const boxStyle = computed(() => (props.ratio === undefined ? undefined : { aspectRatio: String(props.ratio) }))
</script>

<template>
  <span
    ref="root"
    class="t-image"
    :style="boxStyle"
    :data-state="failed ? 'error' : loaded ? 'loaded' : 'loading'"
    data-image
  >
    <img
      v-if="url && !failed"
      class="t-image__img"
      :src="url"
      :alt="alt"
      :loading="direct && lazy ? 'lazy' : undefined"
      decoding="async"
      :style="{ objectFit: fit, objectPosition: position }"
      @load="onLoad"
      @error="onError"
    />
    <span v-if="failed" class="t-image__state" role="img" :aria-label="alt || undefined" :aria-hidden="alt ? undefined : 'true'">
      <slot name="error"><Icon icon="lucide:image" class="t-image__icon" aria-hidden="true" /></slot>
    </span>
    <span v-else-if="!loaded" class="t-image__state" aria-hidden="true">
      <slot name="placeholder" />
    </span>
  </span>
</template>

<style scoped>
.t-image {
  position: relative;
  display: block;
  overflow: hidden;
  background: var(--tnzi-ai-fill-secondary);
}
.t-image[data-state='loaded'] {
  background: transparent;
}
.t-image__img {
  display: block;
  width: 100%;
  height: 100%;
}
.t-image__state {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--tnzi-ai-text-tertiary);
}
.t-image__icon {
  width: 24px;
  height: 24px;
}
</style>
