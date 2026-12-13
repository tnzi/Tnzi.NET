<script setup lang="ts">
/**
 * TMobilePageState - the content of a page that reads its data: a spinner
 * while it loads, an error with a retry button when the read failed, "not
 * found" when there is nothing at that address, and the content otherwise.
 *
 * ```vue
 * <TMobilePageState :loading="loading" :error="error" :not-found="!entry" @retry="load">
 *   <EntryDetails :entry="entry" />
 * </TMobilePageState>
 * ```
 *
 * The first that holds wins: `loading`, `error`, `notFound`, then the
 * default slot. `loading` while content is already shown (a refresh) is
 * the app's to leave out: pass `loading && !entry`.
 *
 * `error` is the failure itself (an `Error`, a message, or `true`): its
 * message is the line under the title; `errorTitle` / `errorText` replace
 * them. Retry is `@retry` (no listener, no button). When the listener
 * returns a promise (`@retry="load"` with an async `load`), the spinner
 * shows from the tap until that promise settles, whatever `loading` and
 * `error` say meanwhile; the app does not clear the error by hand. A
 * listener that returns nothing leaves the state to the props. `notFoundTitle` /
 * `notFoundText`. Slots `loading`, `error` (`{ error, message, retry }`),
 * `not-found` replace a state entirely; `#error-icon` / `#not-found-icon`
 * only the picture. Each state is a `TMobileEmptyState`.
 */
import { computed, ref } from 'vue';
import { useMobileI18n } from '../../i18n';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobilePreloader from '../overlay/TMobilePreloader.vue';
import TMobileEmptyState from './TMobileEmptyState.vue';

defineOptions({ name: 'TMobilePageState' });

const props = withDefaults(defineProps<{
  loading?: boolean;
  /** The failure (`Error`, message, or `true`); `null` / `undefined` / `false` when there is none. */
  error?: unknown;
  notFound?: boolean;
  errorTitle?: string;
  /** The line under the error title (default: the error's message). */
  errorText?: string;
  retryText?: string;
  notFoundTitle?: string;
  notFoundText?: string;
  /** A block in other content instead of filling the page. */
  compact?: boolean;
  /**
   * `@retry`: the retry button's action (no listener, no button). A promise
   * it returns keeps the spinner on until it settles.
   */
  onRetry?: () => unknown;
}>(), {
  loading: false,
  error: undefined,
  notFound: false,
  errorTitle: undefined,
  errorText: undefined,
  retryText: undefined,
  notFoundTitle: undefined,
  notFoundText: undefined,
  compact: false,
  onRetry: undefined,
});

defineSlots<{
  default?: () => unknown;
  loading?: () => unknown;
  error?: (scope: { error: unknown; message: string | undefined; retry: () => void }) => unknown;
  'error-icon'?: () => unknown;
  'not-found'?: () => unknown;
  'not-found-icon'?: () => unknown;
}>();

const { t } = useMobileI18n();
const Preloader = useMobileComponent('Preloader', TMobilePreloader);
/** A retry whose promise has not settled yet. */
const retrying = ref(false);

const failed = computed(() => props.error !== undefined && props.error !== null && props.error !== false && props.error !== '');
const state = computed<'loading' | 'error' | 'not-found' | 'content'>(() => {
  if (props.loading || retrying.value) return 'loading';
  if (failed.value) return 'error';
  if (props.notFound) return 'not-found';
  return 'content';
});

/** The failure's own words, when it has some. */
const message = computed<string | undefined>(() => {
  const error = props.error;
  if (typeof error === 'string') return error;
  if (error instanceof Error) return error.message || undefined;
  if (error && typeof error === 'object' && typeof (error as { message?: unknown }).message === 'string') {
    return (error as { message: string }).message || undefined;
  }
  return undefined;
});

// A retry button only when someone listens for it.
const canRetry = computed(() => typeof props.onRetry === 'function');

function retry(): void {
  if (!props.onRetry || retrying.value) return;
  const result = props.onRetry();
  if (!isPromiseLike(result)) return;
  retrying.value = true;
  // The spinner ends either way; a rejection is thrown on, unhandled as it
  // would have been without this component in between.
  Promise.resolve(result).then(
    () => { retrying.value = false; },
    (error: unknown) => {
      retrying.value = false;
      throw error;
    },
  );
}

function isPromiseLike(value: unknown): value is PromiseLike<unknown> {
  return !!value && typeof (value as { then?: unknown }).then === 'function';
}
</script>

<template>
  <div v-if="state === 'loading'" class="tnzi-mobile-page-state tnzi-mobile-page-state--loading" :class="{ 'tnzi-mobile-page-state--compact': props.compact }" role="status" aria-busy="true">
    <slot name="loading">
      <component :is="Preloader" />
      <span class="tnzi-mobile-page-state__sr">{{ t('common.loading') }}</span>
    </slot>
  </div>
  <template v-else-if="state === 'error'">
    <slot name="error" :error="props.error" :message="message" :retry="retry">
      <TMobileEmptyState
        class="tnzi-mobile-page-state tnzi-mobile-page-state--error"
        role="alert"
        :compact="props.compact"
        :title="props.errorTitle ?? t('pageState.loadFailed')"
        :description="props.errorText ?? message"
        :action-text="canRetry ? (props.retryText ?? t('pageState.retry')) : undefined"
        @action="retry"
      >
        <template #icon>
          <slot name="error-icon">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9.5" /><path d="M12 7.5v5.5M12 16.5h.01" /></svg>
          </slot>
        </template>
      </TMobileEmptyState>
    </slot>
  </template>
  <template v-else-if="state === 'not-found'">
    <slot name="not-found">
      <TMobileEmptyState
        class="tnzi-mobile-page-state tnzi-mobile-page-state--not-found"
        :compact="props.compact"
        :title="props.notFoundTitle ?? t('pageState.notFound')"
        :description="props.notFoundText ?? t('pageState.notFoundHint')"
      >
        <template #icon>
          <slot name="not-found-icon">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="7" /><path d="m20.5 20.5-4.5-4.5M8.5 11h5" /></svg>
          </slot>
        </template>
      </TMobileEmptyState>
    </slot>
  </template>
  <slot v-else />
</template>

<style>
.tnzi-mobile-page-state--loading {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 60%;
  padding: 48px 0;
  box-sizing: border-box;
}
.tnzi-mobile-page-state--loading.tnzi-mobile-page-state--compact {
  min-height: 0;
  padding: 24px 0;
}
.tnzi-mobile-page-state__sr {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip-path: inset(50%);
  white-space: nowrap;
}
</style>
