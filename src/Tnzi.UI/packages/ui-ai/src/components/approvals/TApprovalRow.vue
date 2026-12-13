<script setup lang="ts">
/**
 * TApprovalRow - an approval card (`ApprovalCardModel`) as one row of a list, such as an overview's
 * "needs you" list gathering cards from several conversations: the icon, the title, one line of what
 * is at stake with where the card comes from (`card.source`, a link like on the full card) and the time
 * left, then the answers (`approvalRowChoices`). A card with a recommended answer (`primary`) shows it
 * and the refusal at the row's end and any other answer, quieter, on a line under the row; a card
 * without one shows its answers as peers, all alike in the card's order (at the row's end, or all
 * under it when there are more than fit). Says `expired` once the time is up, like `TApprovalCard`.
 *
 * With `resolution` (the item ended elsewhere: answered on another device, timed out, its run over)
 * the answers give way to a short state ("Approved on your phone").
 *
 * A row has no room for what the full card asks beyond a click: a card with `code` (a code to type)
 * shows a single Open button that emits `open`, for the page to show the full `TApprovalCard`; a
 * card's `feedback` (a refusal with words) is not offered, its plain refusal is.
 *
 * On a narrow screen the title and the line under it truncate, and the answers move under them when
 * the row cannot hold both.
 */
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import TButton from '../controls/TButton.vue'
import { useAiI18n } from '../../i18n/index'
import { formatApprovalCountdown, secondsLeft, type ApprovalCardModel } from '../../headless/approval-card'
import type { ApprovalResolution } from '../../headless/approval-queue'
import { approvalRowChoices, approvalRowDetail, approvalRowState, type ApprovalRowLabels } from '../../headless/approval-row'

const props = defineProps<{
  card: ApprovalCardModel
  /** An answer is on its way: the buttons wait. */
  busy?: boolean
  /** The time left in words, given it as `m:ss`; shown on hover and read out, the row shows the `m:ss`. */
  expiresText: (time: string) => string
  /** How the item ended elsewhere: replaces the answers with a short state. */
  resolution?: ApprovalResolution | null
}>()

const emit = defineEmits<{
  choose: [choiceId: string, code?: string, message?: string]
  expired: []
  /** A card the row cannot answer itself (one asking for a code): show the full card. */
  open: []
}>()

const t = useAiI18n()

const rowLabels = computed<ApprovalRowLabels>(() => {
  const words = t.value.approvals
  return {
    approved: words.rowApproved,
    approvedWhere: words.rowApprovedWhere,
    declined: words.rowDeclined,
    declinedWhere: words.rowDeclinedWhere,
    expired: words.rowExpired,
    cancelled: words.rowCancelled,
    onPhone: words.rowOnPhone,
    onTablet: words.rowOnTablet,
    onDesktop: words.rowOnDesktop,
    onDevice: words.rowOnDevice,
  }
})

const split = computed(() => approvalRowChoices(props.card.choices))
const detail = computed(() => approvalRowDetail(props.card))
const state = computed(() => (props.resolution ? approvalRowState(props.resolution, rowLabels.value) : null))
const stateTitle = computed(() => {
  const resolution = props.resolution
  if (!resolution) return undefined
  const at = resolution.resolvedAt ? new Date(resolution.resolvedAt) : null
  const time = at && !Number.isNaN(at.getTime()) ? at.toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' }) : null
  return [resolution.optionLabel, time].filter(Boolean).join(' · ') || undefined
})

function openSource(event: MouseEvent): void {
  const source = props.card.source
  if (!source?.open) return
  if (source.href && (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0)) return
  event.preventDefault()
  source.open()
}

const now = ref(Date.now())
let timer: ReturnType<typeof setInterval> | null = null
const left = computed(() => secondsLeft(props.card.expiresAt, now.value))
const countdown = computed(() => formatApprovalCountdown(left.value))
const answerable = computed(() => !props.busy && left.value > 0)

function stop(): void {
  if (timer !== null) clearInterval(timer)
  timer = null
}

function tick(): void {
  now.value = Date.now()
  if (left.value > 0 || timer === null) return
  stop()
  emit('expired')
}

onMounted(() => {
  // A row that already ended has no time left to count.
  if (props.resolution) return
  timer = setInterval(tick, 1000)
  tick()
})

watch(() => !!props.resolution, (ended) => {
  if (ended) stop()
})

onBeforeUnmount(stop)
</script>

<template>
  <div class="t-approval-row" role="group" :aria-label="card.title" :data-approval="card.key">
    <div class="t-approval-row__main">
      <Icon v-if="card.icon" :icon="card.icon" class="t-approval-row__icon" aria-hidden="true" />
      <div class="t-approval-row__text">
        <span class="t-approval-row__title" :title="card.title">{{ card.title }}</span>
        <span class="t-approval-row__meta">
          <component
            :is="card.source.href ? 'a' : card.source.open ? 'button' : 'span'"
            v-if="card.source?.label"
            :type="!card.source.href && card.source.open ? 'button' : undefined"
            :href="card.source.href || undefined"
            class="t-approval-row__source"
            :class="{ 'is-link': !!(card.source.href || card.source.open) }"
            :title="card.source.label"
            data-approval-source
            @click="openSource"
          >{{ card.source.label }}</component>
          <span v-if="detail" class="t-approval-row__detail" :title="detail" data-approval-detail>{{ detail }}</span>
          <span
            v-if="!resolution"
            class="t-approval-row__time"
            :title="expiresText(countdown)"
            :aria-label="expiresText(countdown)"
            data-approval-time
          >{{ countdown }}</span>
        </span>
      </div>
      <span
        v-if="state"
        class="t-approval-row__state"
        :class="`is-${state.tone}`"
        :title="stateTitle"
        role="status"
        :data-approval-state="resolution?.status"
      >{{ state.text }}</span>
      <div v-else class="t-approval-row__actions">
        <TButton
          v-if="card.code"
          class="t-approval-row__choice"
          size="sm"
          variant="primary"
          :disabled="left === 0"
          data-approval-open
          @click="emit('open')"
        >
          {{ t.approvals.rowOpen }}
        </TButton>
        <template v-else>
          <TButton
            v-for="choice in split.row"
            :key="choice.id"
            class="t-approval-row__choice"
            :class="`is-${choice.tone}`"
            size="sm"
            :variant="choice.primary ? 'primary' : 'secondary'"
            :disabled="!answerable || choice.disabled"
            :data-choice="choice.id"
            @click="emit('choose', choice.id)"
          >
            {{ choice.label }}
          </TButton>
        </template>
      </div>
    </div>
    <div v-if="!state && !card.code && split.below.length" class="t-approval-row__more" data-approval-more-choices>
      <TButton
        v-for="choice in split.below"
        :key="choice.id"
        class="t-approval-row__choice"
        :class="`is-${choice.tone}`"
        size="sm"
        :variant="split.peers ? 'secondary' : 'ghost'"
        :disabled="!answerable || choice.disabled"
        :data-choice="choice.id"
        @click="emit('choose', choice.id)"
      >
        {{ choice.label }}
      </TButton>
    </div>
  </div>
</template>

<style scoped>
.t-approval-row {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
  width: 100%;
  box-sizing: border-box;
  padding: 8px 10px;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-fill-card);
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-chat-font-size-label);
  line-height: 1.4;
}
.t-approval-row__main {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 10px;
  min-width: 0;
}
.t-approval-row__icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-accent-text);
}
/* Takes what the answers leave; below about 9rem the answers wrap under it instead. */
.t-approval-row__text {
  display: flex;
  flex: 1 1 9rem;
  flex-direction: column;
  min-width: 0;
}
.t-approval-row__title {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-weight: 600;
}
.t-approval-row__meta {
  display: flex;
  align-items: baseline;
  gap: 6px;
  min-width: 0;
  color: var(--tnzi-ai-text-secondary);
  font-size: var(--tnzi-ai-chat-font-size-caption);
}
.t-approval-row__source {
  flex: 0 1 auto;
  min-width: 0;
  max-width: 50%;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--tnzi-ai-text-tertiary);
  font: inherit;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  text-align: left;
  text-decoration: none;
}
.t-approval-row__source.is-link { color: var(--tnzi-ai-accent-text); cursor: pointer; }
.t-approval-row__source.is-link:hover { text-decoration: underline; }
.t-approval-row__source:focus-visible { outline: var(--tnzi-ai-focus-outline); outline-offset: 2px; border-radius: var(--tnzi-ai-control-radius-tiny); }
.t-approval-row__detail {
  flex: 1 1 auto;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-approval-row__time {
  flex: none;
  margin-left: auto;
  color: var(--tnzi-ai-text-tertiary);
  font-variant-numeric: tabular-nums;
}
.t-approval-row__actions {
  display: flex;
  flex: none;
  flex-wrap: wrap;
  justify-content: flex-end;
  gap: 6px;
  max-width: 100%;
  margin-left: auto;
}
.t-approval-row__choice {
  min-width: 0;
  max-width: 100%;
}
.t-approval-row__state {
  flex: none;
  max-width: 100%;
  margin-left: auto;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: var(--tnzi-ai-chat-font-size-caption);
  font-weight: 600;
}
.t-approval-row__state.is-allow { color: var(--tnzi-ai-success); }
.t-approval-row__state.is-deny { color: var(--tnzi-ai-danger); }
.t-approval-row__state.is-muted { color: var(--tnzi-ai-text-tertiary); }
.t-approval-row__more {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  padding-left: calc(var(--tnzi-ai-control-icon-size-sm) + 10px);
}
</style>
