<script setup lang="ts">
/**
 * `TLoadState` - the body of something that reads its data: a spinner while
 * it loads, an error alert with a Retry button when the read failed, the
 * content otherwise.
 *
 * ```vue
 * <TLoadState :loading="loading" :error="error" @retry="load">
 *   <SessionsTable :rows="rows" />
 * </TLoadState>
 * ```
 *
 * `error` is the failure itself (an `Error`, a message, or `true`); its
 * message is the alert's text, `errorTitle` its title (default "Failed to
 * load data"). The Retry button shows only when someone listens to `retry`.
 * `loading` wins over `error`; pass `loading && !rows` to keep the content on
 * screen during a refresh. Slots `loading` and `error` (`{ error, message,
 * retry }`) replace a state. `TDetailSection` and `TDetailBlock` render one
 * around their body when given `loading` / `error`.
 */
import { computed, getCurrentInstance } from 'vue'
import { NAlert, NButton, NSpin } from 'naive-ui'
import { translateChromeKey } from '../../i18n/translate'

defineOptions({ name: 'TLoadState' })

const props = withDefaults(defineProps<{
  loading?: boolean
  /** The failure (`Error`, message, or `true`); `null` / `undefined` / `false` when there is none. */
  error?: unknown
  errorTitle?: string
  retryText?: string
  /** Height kept while loading, so the panel does not jump (number = px). */
  minHeight?: number | string
}>(), {
  loading: false,
  error: undefined,
  errorTitle: undefined,
  retryText: undefined,
  minHeight: 96,
})

const emit = defineEmits<{ (e: 'retry'): void }>()

defineSlots<{
  default?: () => unknown
  loading?: () => unknown
  error?: (scope: { error: unknown; message: string | undefined; retry: () => void }) => unknown
}>()

const instance = getCurrentInstance()
const canRetry = computed(() => !!instance?.vnode.props?.onRetry)

const failed = computed(() => props.error !== undefined && props.error !== null && props.error !== false && props.error !== '')
const message = computed<string | undefined>(() => {
  const error = props.error
  if (typeof error === 'string') return error
  if (error && typeof error === 'object' && typeof (error as { message?: unknown }).message === 'string') {
    return (error as { message: string }).message || undefined
  }
  return undefined
})
const minHeightStyle = computed(() => (typeof props.minHeight === 'number' ? `${props.minHeight}px` : props.minHeight))
const retry = () => emit('retry')
</script>

<template>
  <div v-if="props.loading" class="t-load-state t-load-state--loading" :style="{ minHeight: minHeightStyle }" role="status" aria-busy="true">
    <slot name="loading">
      <NSpin size="small" />
    </slot>
  </div>
  <template v-else-if="failed">
    <slot name="error" :error="props.error" :message="message" :retry="retry">
      <NAlert type="error" class="t-load-state t-load-state--error" :title="props.errorTitle ?? translateChromeKey('admin.crud.fetchError', 'Failed to load data')">
        <div class="t-load-state__error-body">
          <span v-if="message" class="t-load-state__message">{{ message }}</span>
          <NButton v-if="canRetry" size="small" tertiary @click="retry">
            {{ props.retryText ?? translateChromeKey('admin.crud.retry', 'Retry') }}
          </NButton>
        </div>
      </NAlert>
    </slot>
  </template>
  <slot v-else />
</template>

<style scoped>
.t-load-state--loading {
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 12px 0;
}
.t-load-state__error-body {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
}
.t-load-state__message {
  min-width: 0;
  overflow-wrap: anywhere;
}
</style>
