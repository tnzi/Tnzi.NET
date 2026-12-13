<script setup lang="ts">
/**
 * @experimental
 * TGuestPage - the frame of a standalone page outside the shell: an account
 * page reached from a mail, terms and privacy, a shared conversation, "you are
 * signed in, return to the app". One centred column on the page's surface,
 * with the corners of the page for what sits above it: a language switch at
 * the end (`#corner`), a logo or a back link at the start (`#corner-start`).
 *
 *   <TGuestPage width="narrow">
 *     <template #corner><TPickerTrigger label="Language" :text="lang" ... /></template>
 *     <h1>Delete your account</h1>
 *     ...
 *   </TGuestPage>
 *
 * `width` is the column's tier: `narrow` (360px, a confirmation or a short
 * form, as wide as the sign-in page's), `default` (480px), `wide` (720px, a
 * legal text or a shared conversation); a number or a CSS length for another.
 * `top` and `bottom` are the space above and below the column (numbers are
 * px); on a phone (640px and narrower) the top space is at most 56px, just
 * clear of the corners, so the content does not start halfway down. The column keeps 16px from the
 * screen's edges.
 *
 * The page scrolls with the document. It sets no type styles beyond the
 * body's: the content brings its own headings and text.
 */
import { computed } from 'vue'

type GuestPageWidth = 'narrow' | 'default' | 'wide'

const WIDTHS: Record<GuestPageWidth, string> = { narrow: '360px', default: '480px', wide: '720px' }

const props = withDefaults(
  defineProps<{
    width?: GuestPageWidth | number | string
    /** Space above the column (number = px). */
    top?: number | string
    /** Space below the column (number = px). */
    bottom?: number | string
  }>(),
  { width: 'default', top: 72, bottom: 96 },
)

const toLength = (value: number | string) => (typeof value === 'number' ? `${value}px` : value)
const style = computed(() => ({
  '--t-guest-page-width': typeof props.width === 'string' && props.width in WIDTHS ? WIDTHS[props.width as GuestPageWidth] : toLength(props.width),
  '--t-guest-page-top': toLength(props.top),
  '--t-guest-page-bottom': toLength(props.bottom),
}))
</script>

<template>
  <main class="t-guest-page" :style="style" data-guest-page>
    <div v-if="$slots['corner-start'] || $slots.corner" class="t-guest-page__corners">
      <div class="t-guest-page__corner" data-guest-corner-start><slot name="corner-start" /></div>
      <div class="t-guest-page__corner t-guest-page__corner--end" data-guest-corner><slot name="corner" /></div>
    </div>
    <div class="t-guest-page__column">
      <slot />
    </div>
  </main>
</template>

<style scoped>
.t-guest-page {
  position: relative;
  min-height: 100dvh;
  box-sizing: border-box;
  padding: var(--t-guest-page-top) 16px var(--t-guest-page-bottom);
  background: var(--tnzi-ai-surface);
  color: var(--tnzi-ai-text);
  font-family: var(--tnzi-ai-font-body);
}
/* No `dvh` (Safari before 15.4): the same bound in `vh`. A `vh` line before
   the `dvh` one would not do: CSS minifiers drop it as overridden. */
@supports not (height: 1dvh) {
  .t-guest-page {
    min-height: 100vh;
  }
}
/* The corners sit over the top space, not in the column's flow: the column
   starts at the same height with or without them. */
.t-guest-page__corners {
  position: absolute;
  top: 12px;
  left: 12px;
  right: 12px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: var(--tnzi-ai-gap-sm, 8px);
}
.t-guest-page__corner {
  display: flex;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs, 4px);
  min-width: 0;
}
.t-guest-page__corner--end {
  margin-left: auto;
}
.t-guest-page__column {
  width: 100%;
  max-width: var(--t-guest-page-width);
  margin: 0 auto;
}
@media (max-width: 640px) {
  .t-guest-page {
    padding-top: min(var(--t-guest-page-top), 56px);
  }
}
</style>
