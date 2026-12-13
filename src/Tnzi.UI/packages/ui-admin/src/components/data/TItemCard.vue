<template>
  <div
    class="t-item-card t-surface-card"
    :class="{
      't-item-card--clickable': clickable,
      't-item-card--selected': selected,
      't-item-card--muted': muted,
      't-item-card--with-footer': $slots.footer,
    }"
    :role="clickable ? 'button' : undefined"
    :tabindex="clickable ? 0 : undefined"
    :aria-pressed="clickable && selected ? 'true' : undefined"
    @click="onActivate"
    @keydown="onKeydown"
  >
    <!-- Selection checkbox: activating it must not also open the card. Both keys
         are stopped, never prevented: NCheckbox is a `role="checkbox"` div that
         toggles on keyup, so cutting the keydown here leaves its own behaviour
         (and its Space scroll-prevention) intact while the card stops hearing it. -->
    <div
      v-if="selectable"
      class="t-item-card__check"
      @click.stop
      @keydown.enter.stop
      @keydown.space.stop
    >
      <NCheckbox :checked="checked" @update:checked="(v: boolean) => emit('update:checked', v)" />
    </div>

    <slot name="leading">
      <div v-if="avatar || icon" class="t-item-card__glyph" :class="`t-item-card__glyph--${iconTone}`">
        <img v-if="avatar" :src="avatar" :alt="title" class="t-item-card__avatar" />
        <TSvgIcon v-else-if="icon" :icon="icon" :size="20" />
      </div>
    </slot>

    <div class="t-item-card__main">
      <div class="t-item-card__top">
        <slot name="title">
          <span class="t-item-card__title" :title="title">{{ title }}</span>
        </slot>
        <slot name="tags">
          <NTag
            v-for="(tag, i) in tags"
            :key="i"
            size="small"
            round
            :bordered="false"
            :type="tag.type ?? 'default'"
            :title="tag.title"
          >
            {{ tag.label }}
          </NTag>
        </slot>
      </div>

      <slot name="meta">
        <div v-if="subtitle || meta.length" class="t-item-card__meta">
          <span v-if="subtitle" class="t-item-card__desc" :title="subtitle">{{ subtitle }}</span>
          <template v-for="(m, i) in meta" :key="i">
            <!-- A linked item is its own target: its click and keys stop at the
                 link so the card behind it does not open as well. -->
            <a
              v-if="metaHref(m)"
              class="t-item-card__meta-item t-item-card__meta-item--link"
              :class="m.tone && m.tone !== 'default' ? `t-item-card__meta-item--${m.tone}` : undefined"
              :href="metaHref(m)"
              :title="m.title ?? m.text"
              :target="m.href && m.external ? '_blank' : undefined"
              :rel="m.href && m.external ? 'noopener noreferrer' : undefined"
              @click.stop="onMetaClick($event, m)"
              @keydown.enter.stop
              @keydown.space.stop
            >
              <TSvgIcon v-if="m.icon" :icon="m.icon" :size="13" />
              <span class="t-item-card__meta-text">{{ m.text }}</span>
            </a>
            <span
              v-else
              class="t-item-card__meta-item"
              :class="m.tone && m.tone !== 'default' ? `t-item-card__meta-item--${m.tone}` : undefined"
              :title="m.title ?? m.text"
            >
              <TSvgIcon v-if="m.icon" :icon="m.icon" :size="13" />
              <span class="t-item-card__meta-text">{{ m.text }}</span>
            </span>
          </template>
        </div>
      </slot>

      <slot />
    </div>

    <slot name="trailing">
      <div v-if="amount !== undefined" class="t-item-card__amount">
        <span class="t-item-card__amount-value">{{ amount }}</span>
        <span v-if="amountLabel" class="t-item-card__amount-label">{{ amountLabel }}</span>
      </div>
    </slot>

    <!-- Row operations: stop BOTH activation keys, and stop only - never prevent.
         A native button activates on Space at keyup and the browser already
         suppresses the scroll, so stopping the keydown here is what keeps the
         control working while the card behind it stays shut. -->
    <div
      v-if="$slots.actions"
      class="t-item-card__ops"
      @click.stop
      @keydown.enter.stop
      @keydown.space.stop
    >
      <slot name="actions" />
    </div>

    <TSvgIcon v-else-if="clickable" icon="mdi:chevron-right" :size="18" class="t-item-card__chev" />

    <!-- A full-width band under the row for what belongs to the record but not
         to its title line: a nested list, a breakdown, a sub-form. It wraps
         below whatever the row holds and, like the operations, keeps its own
         controls from opening the card. -->
    <div
      v-if="$slots.footer"
      class="t-item-card__footer"
      @click.stop
      @keydown.enter.stop
      @keydown.space.stop
    >
      <slot name="footer" />
    </div>
  </div>
</template>

<script setup lang="ts">
/**
 * TItemCard - one record as a horizontal card instead of a table row.
 *
 * The shape a document list actually wants: a strong title with its status
 * chips beside it, a muted meta line underneath (date · party · reference), the
 * figure that matters right-aligned, and the row's operations at the end. A
 * table can only give every field the same weight in a fixed-width column; this
 * gives the record a hierarchy, and it survives narrow widths by refolding
 * instead of scrolling sideways.
 *
 * Use it for records a human reads as a DOCUMENT (invoices, payments, files,
 * templates, messages). Keep a table for records a human reads as a GRID -
 * dense numeric registers, ledgers, anything compared column-by-column.
 *
 * Every visual part is also a slot, so a page can keep the chrome (click
 * target, selection, hover, keyboard access, refold rules) and replace any
 * single region without re-implementing the card. `#footer` adds a full-width
 * band under the row for what belongs to the record but not to its title line
 * (a nested list, a breakdown); its controls are isolated like `#actions`.
 *
 * The doc comment lives here rather than above the root element on purpose: a
 * comment node at the top of `<template>` makes the component multi-root, which
 * silently breaks class/attribute fallthrough onto the card.
 */
import { NCheckbox, NTag } from 'naive-ui'
import { TSvgIcon } from '@tnzi/ui'
import { useRouter, type RouteLocationRaw } from 'vue-router'

export type ItemCardTone = 'default' | 'primary' | 'info' | 'success' | 'warning' | 'error'

export interface ItemCardTag {
  label: string
  type?: 'default' | 'primary' | 'info' | 'success' | 'warning' | 'error'
  /** Tooltip (`title` attribute): what the chip means, when its label alone does not say. */
  title?: string
}

export interface ItemCardMeta {
  /** Iconify name rendered before the text. */
  icon?: string
  text: string
  /** `title` attribute when the text is truncated. */
  title?: string
  /** Colour of the item (a due date that has passed reads `error`). Default muted. */
  tone?: ItemCardTone
  /** Link target outside the app (a URL, `mailto:`, `tel:`). The item becomes a link that does not open the card. */
  href?: string
  /** With `href`: open in a new tab. */
  external?: boolean
  /** Route inside the app (vue-router), the same as `href` otherwise. Wins over `href`. */
  to?: RouteLocationRaw
}

interface Props {
  /** The one thing the reader scans for. */
  title: string
  /** Free description line; truncates with an ellipsis rather than wrapping. */
  subtitle?: string
  /** Iconify glyph in the leading tile. Ignored when `avatar` is set. */
  icon?: string
  /** Image URL for the leading tile (wins over `icon`). */
  avatar?: string
  /** Tint of the leading tile. */
  iconTone?: ItemCardTone
  /** Muted `icon · text` chips under the title. */
  meta?: ItemCardMeta[]
  /** Chips beside the title (status, kind, reference). */
  tags?: ItemCardTag[]
  /** Pre-formatted figure shown right-aligned (money, count, size). */
  amount?: string
  /** Small muted line under the figure (e.g. "balance due"). */
  amountLabel?: string
  /** Whole card opens the record: pointer, hover lift, Enter/Space, `click`. */
  clickable?: boolean
  /** Render a selection checkbox at the head of the card. */
  selectable?: boolean
  /** Checkbox state (`v-model:checked`). */
  checked?: boolean
  /** Selected styling (tinted background + primary border). */
  selected?: boolean
  /** Retired record (voided / disabled): dimmed, figure struck through. */
  muted?: boolean
}

const props = withDefaults(defineProps<Props>(), {
  subtitle: undefined,
  icon: undefined,
  avatar: undefined,
  iconTone: 'default',
  meta: () => [],
  tags: () => [],
  amount: undefined,
  amountLabel: undefined,
  clickable: false,
  selectable: false,
  checked: false,
  selected: false,
  muted: false,
})

const emit = defineEmits<{
  click: [event: Event]
  'update:checked': [value: boolean]
}>()

defineSlots<{
  /** Extra content under the meta line (progress bars, inline previews). */
  default?: () => unknown
  /** Replaces the avatar/icon tile. */
  leading?: () => unknown
  /** Replaces the title text (keeps the tag row). */
  title?: () => unknown
  /** Replaces the tag row. */
  tags?: () => unknown
  /** Replaces the meta line. */
  meta?: () => unknown
  /** Replaces the right-aligned figure block. */
  trailing?: () => unknown
  /** Row operations; clicks and Enter/Space are stopped from opening the card. */
  actions?: () => unknown
  /** Full-width band under the row (a nested list, a breakdown); isolated like `actions`. */
  footer?: () => unknown
}>()

// Optional (a plain inject, `undefined` without a router installed): a card
// rendered outside a router keeps its `href` links and renders `to` items as
// plain text.
const router = useRouter() as ReturnType<typeof useRouter> | undefined

function metaHref(m: ItemCardMeta): string | undefined {
  if (m.to !== undefined && router) return router.resolve(m.to).href
  return m.href || undefined
}

function onMetaClick(event: MouseEvent, m: ItemCardMeta): void {
  if (m.to === undefined || !router) return
  // Modified clicks keep the browser's own behaviour (new tab, new window).
  if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return
  event.preventDefault()
  void router.push(m.to)
}

function onActivate(event: MouseEvent): void {
  if (!props.clickable) return
  emit('click', event)
}

function onKeydown(event: KeyboardEvent): void {
  if (!props.clickable) return
  if (event.key === 'Enter' || event.key === ' ') {
    // Space would otherwise scroll the page; both keys "activate" the card.
    event.preventDefault()
    emit('click', event)
  }
}
</script>

<style scoped>
.t-item-card {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 12px 14px;
  border: var(--tnzi-surface-card-border);
  box-shadow: var(--tnzi-surface-card-shadow);
  border-radius: var(--tnzi-admin-radius-md, 8px);
  background: var(--tnzi-surface-card-bg);
  transition: border-color 0.15s, box-shadow 0.15s;
}
.t-item-card--clickable {
  cursor: pointer;
}
.t-item-card--clickable:hover {
  border-color: var(--tnzi-primary);
  box-shadow: var(--tnzi-surface-card-shadow-hover);
}
.t-item-card--clickable:focus-visible {
  outline: 2px solid var(--tnzi-primary);
  outline-offset: 2px;
}
.t-item-card--selected {
  border-color: var(--tnzi-primary);
  box-shadow: var(--tnzi-surface-ring-selected);
  background: rgb(var(--tnzi-primary-rgb) / 0.05);
}
/* A voided document stays listed and readable, but reads as retired rather
   than as money that moved. */
.t-item-card--muted {
  opacity: 0.62;
}
.t-item-card--muted .t-item-card__amount-value {
  text-decoration: line-through;
}

/* With a footer the card is two lines: the row, then the band. The row keeps
   its own gap; the band sits a little closer. */
.t-item-card--with-footer {
  flex-wrap: wrap;
  row-gap: 10px;
}
.t-item-card__footer {
  flex: 1 0 100%;
  min-width: 0;
}
.t-item-card__check {
  flex-shrink: 0;
}
.t-item-card__glyph {
  width: 38px;
  height: 38px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: var(--tnzi-admin-radius-md, 8px);
  overflow: hidden;
  background: rgb(23 38 60 / 0.06);
  color: var(--tnzi-base-text-muted);
}
.t-item-card__glyph--primary { background: var(--tnzi-primary); color: var(--tnzi-on-primary, #fff); }
.t-item-card__glyph--info { background: var(--tnzi-info); color: var(--tnzi-on-info, #fff); }
.t-item-card__glyph--success { background: var(--tnzi-success); color: var(--tnzi-on-success, #fff); }
.t-item-card__glyph--warning { background: var(--tnzi-warning); color: var(--tnzi-on-warning, #fff); }
.t-item-card__glyph--error { background: var(--tnzi-error); color: var(--tnzi-on-error, #fff); }
.t-item-card__avatar {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.t-item-card__main {
  flex: 1 1 auto;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 5px;
}
.t-item-card__top {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}
.t-item-card__title {
  font-size: 14.5px;
  font-weight: 600;
  color: var(--tnzi-base-text);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.t-item-card__meta {
  /* Wraps: a meta line longer than the card moves its next item to a new line
     instead of widening the card past its container. */
  display: flex;
  flex-wrap: wrap;
  min-width: 0;
  gap: 4px 16px;
  font-size: 12.5px;
  color: var(--tnzi-base-text-muted);
}
.t-item-card__meta > span {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  flex: 0 1 auto;
  min-width: 0;
  max-width: 100%;
}
.t-item-card__meta > a {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  flex: 0 1 auto;
  min-width: 0;
  max-width: 100%;
}
.t-item-card__meta-item > svg {
  flex-shrink: 0;
}
.t-item-card__meta-item--link {
  color: var(--tnzi-primary-text, var(--tnzi-primary));
  text-decoration: none;
  border-radius: 3px;
}
.t-item-card__meta-item--link:hover .t-item-card__meta-text {
  text-decoration: underline;
}
.t-item-card__meta-item--link:focus-visible {
  outline: 2px solid var(--tnzi-primary);
  outline-offset: 1px;
}
/* After the link colour, so a toned link keeps its tone. */
.t-item-card__meta-item--primary { color: var(--tnzi-primary-text, var(--tnzi-primary)); }
.t-item-card__meta-item--info { color: var(--tnzi-info-text, var(--tnzi-info)); }
.t-item-card__meta-item--success { color: var(--tnzi-success-text, var(--tnzi-success)); }
.t-item-card__meta-item--warning { color: var(--tnzi-warning-text, var(--tnzi-warning)); }
.t-item-card__meta-item--error { color: var(--tnzi-error-text, var(--tnzi-error)); }
/* An item longer than a whole line truncates; its full text is the item's
   `title` (the `title` of the meta entry, else its text). */
.t-item-card__meta-text {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
/* `display: block`, not the meta inline-flex: text-overflow only ellipsises
   inline text - inside a flex container the text becomes an anonymous flex
   item and the overflow clips mid-word instead. */
.t-item-card__meta .t-item-card__desc {
  display: block;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  flex-shrink: 1 !important;
}

.t-item-card__amount {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 2px;
  flex: 0 0 auto;
  text-align: right;
}
.t-item-card__amount-value {
  font-size: 15px;
  font-weight: 700;
  color: var(--tnzi-base-text);
  font-variant-numeric: tabular-nums;
}
.t-item-card__amount-label {
  font-size: 11.5px;
  color: var(--tnzi-base-text-muted);
}

.t-item-card__ops {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}
.t-item-card__chev {
  flex-shrink: 0;
  color: var(--tnzi-base-text-muted);
}

/* Phones: the one-row card refolds into fixed bands so every card reads the
   same regardless of how long the title or tag row is:
     [✓] title (ellipsised)
         tags
         meta
     figure ················ actions / chevron                              */
@media (max-width: 660px) {
  .t-item-card {
    flex-wrap: wrap;
    align-items: flex-start;
    row-gap: 8px;
  }
  .t-item-card__check {
    margin-top: 3px;
  }
  /* Row 1 = checkbox/glyph + text block only; the basis claims the row minus
     the leading column so the figure and actions are pushed to their own row
     instead of crushing the title. */
  .t-item-card__main {
    flex: 1 1 calc(100% - 56px);
  }
  /* The title always owns a full line and the tags drop below it - with tags
     inline the fold point depended on title length, so no two cards folded
     the same way. */
  .t-item-card__top {
    flex-wrap: wrap;
  }
  .t-item-card__title {
    flex-basis: 100%;
  }
  .t-item-card__amount {
    align-items: flex-start;
    text-align: left;
  }
  .t-item-card__ops {
    margin-left: auto;
  }
  .t-item-card__chev {
    margin-left: auto;
  }
}
</style>
