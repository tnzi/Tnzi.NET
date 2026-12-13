<script setup lang="ts">
/**
 * TTagInput - a field that turns typed words into tags: keywords, a list of
 * domains, email addresses to invite.
 *
 * Typing then Enter or a separator (`,` by default) adds what was typed as a
 * tag; leaving the field adds it too. Backspace in an empty field removes the
 * last tag. A paste that holds separators or line breaks adds every piece at
 * once; a paste of one word is typed as usual. Each tag has a remove button.
 *
 * A tag is refused when it is already there (letter case aside, unless
 * `caseSensitive`), when the list holds `max` already, when it is longer than
 * `maxLength`, or when `validate` returns words for it ("Not a domain"). A
 * refusal shows its reason under the field (announced) and fires `reject`;
 * text refused on Enter stays in the field to be corrected. A tag already in
 * `v-model` that `validate` refuses is marked in the danger colour, its
 * reason as its tooltip and its screen reader text.
 *
 * Looks like a `.t-input` and takes its tier (`size`, else its scope's); it
 * grows in height as tags wrap. `class` and `style` go on the box; every other
 * attribute (`id`, `aria-*`, `name`) on the text field, so it fits a
 * `TField`'s slot.
 *
 * `labels` shows a tag by a friendlier name than its value (an account id as
 * the account's name, a code in the page's language): a function or a map from
 * value to label. Only what is shown changes (the tag, its remove button's
 * name, a refusal's words); `v-model` and `reject` keep the values. A value
 * without a label shows as itself.
 */
import { computed, ref, useAttrs, useId } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { fieldWidthStyle, type FieldWidth } from './field-width'
import { fillText, useControlsText } from './controls-text'
import { addTags, checkTag, hasTagSeparator, splitTagText, tagLabelOf, TAG_INPUT_SEPARATORS, type TagLabels, type TagRejection, type TagValidator } from './tag-input'

defineOptions({ inheritAttrs: false })

const props = withDefaults(
  defineProps<{
    placeholder?: string
    /** How many tags the list holds at most. */
    max?: number
    /** How many characters one tag has at most. */
    maxLength?: number
    /** A tag's own check: words that say what is wrong refuse it. */
    validate?: TagValidator
    /** Characters that end a tag as Enter does. */
    separators?: readonly string[]
    caseSensitive?: boolean
    /** How a tag reads on screen: a function of its value, or a map from value to label. The model keeps the values. */
    labels?: TagLabels
    disabled?: boolean
    size?: ControlSize
    width?: FieldWidth
  }>(),
  {
    placeholder: '',
    max: undefined,
    maxLength: undefined,
    validate: undefined,
    separators: () => TAG_INPUT_SEPARATORS,
    caseSensitive: false,
    labels: undefined,
    disabled: false,
    size: undefined,
    width: undefined,
  },
)

const tags = defineModel<string[]>({ default: () => [] })
const emit = defineEmits<{ reject: [rejected: TagRejection[]] }>()

const attrs = useAttrs()
const words = useControlsText()
const resolvedSize = useControlSize(() => props.size)
const messageId = useId()
const field = ref<HTMLInputElement | null>(null)
const draft = ref('')
const message = ref('')

const rules = computed(() => ({ max: props.max, maxLength: props.maxLength, validate: props.validate, caseSensitive: props.caseSensitive }))
const full = computed(() => props.max !== undefined && tags.value.length >= props.max)

/* A function, not a computed: `useAttrs()` is not reactive. */
function fieldAttrs(): Record<string, unknown> {
  const { class: _class, style: _style, ...rest } = attrs
  return rest
}
function describedBy(): string | undefined {
  const own = attrs['aria-describedby']
  return [typeof own === 'string' ? own : '', message.value ? messageId : ''].filter(Boolean).join(' ') || undefined
}

/* What is wrong with a tag already in the list, if anything. */
function problemOf(tag: string): string | null {
  const failed = checkTag(tag, rules.value)
  return failed ? reasonText(failed) : null
}

function reasonText(rejection: TagRejection): string {
  switch (rejection.reason) {
    case 'duplicate':
      return fillText(words.value.tagDuplicate, { value: props.labels ? labelOf(existingTag(rejection.value) ?? rejection.value) : rejection.value })
    case 'tooLong':
      return fillText(words.value.tagTooLong, { max: props.maxLength ?? 0 })
    case 'tooMany':
      return fillText(words.value.tagTooMany, { max: props.max ?? 0 })
    default:
      return rejection.message ?? ''
  }
}

/* The tag already in the list that `value` repeats (letter case aside, unless `caseSensitive`). */
function existingTag(value: string): string | undefined {
  const same = (tag: string) => (props.caseSensitive ? tag === value : tag.toLocaleLowerCase() === value.toLocaleLowerCase())
  return tags.value.find(same)
}

function labelOf(value: string): string {
  return tagLabelOf(value, props.labels)
}

/** Adds the candidates; true when none was refused. */
function add(candidates: string[]): boolean {
  if (candidates.length === 0) return true
  const result = addTags(tags.value, candidates, rules.value)
  if (result.tags.length !== tags.value.length) tags.value = result.tags
  message.value = result.rejected.length > 0 ? reasonText(result.rejected[0]!) : ''
  if (result.rejected.length > 0) emit('reject', result.rejected)
  return result.rejected.length === 0
}

/* The draft as tags; it is cleared when all were taken, kept to be corrected otherwise. */
function commitDraft(): void {
  const pieces = splitTagText(draft.value, props.separators)
  if (pieces.length === 0) {
    draft.value = ''
    return
  }
  if (add(pieces)) draft.value = ''
}

function remove(index: number): void {
  if (props.disabled) return
  tags.value = tags.value.filter((_, i) => i !== index)
  message.value = ''
  field.value?.focus()
}

function onKeydown(event: KeyboardEvent): void {
  if (event.isComposing || event.keyCode === 229) return
  if (event.key === 'Enter' || props.separators.includes(event.key)) {
    /* Enter in an empty field is the form's (a submit); a separator never types. */
    if (event.key === 'Enter' && draft.value.trim() === '') return
    event.preventDefault()
    commitDraft()
  } else if (event.key === 'Backspace' && draft.value === '' && tags.value.length > 0) {
    event.preventDefault()
    tags.value = tags.value.slice(0, -1)
    message.value = ''
  }
}

function onInput(event: Event): void {
  const field = event.target as HTMLInputElement
  const typed = field.value
  if (message.value) message.value = ''
  /* A separator typed where keydown could not see it (an Android keyboard
     reports "Unidentified"): what came before it becomes tags, the rest stays. */
  let cut = -1
  let width = 0
  for (const separator of props.separators) {
    const at = separator ? typed.lastIndexOf(separator) : -1
    if (at > cut) {
      cut = at
      width = separator.length
    }
  }
  if (cut < 0) {
    draft.value = typed
    return
  }
  const done = typed.slice(0, cut)
  const rest = typed.slice(cut + width)
  draft.value = add(splitTagText(done, props.separators)) ? rest : `${done}${rest}`
  /* The field shows the draft even when it equals what it was before the separator. */
  field.value = draft.value
}

function onPaste(event: ClipboardEvent): void {
  const text = event.clipboardData?.getData('text') ?? ''
  if (!hasTagSeparator(text, props.separators)) return
  event.preventDefault()
  const pieces = splitTagText(`${draft.value}${text}`, props.separators)
  add(pieces)
  draft.value = ''
}

function onBlur(): void {
  if (draft.value.trim()) commitDraft()
}

/* A press on the box (between tags) puts the caret in the field. */
function focusField(event: MouseEvent): void {
  if (event.target === event.currentTarget) field.value?.focus()
}
</script>

<template>
  <div
    class="t-tag-input"
    :class="[attrs.class, { 'is-disabled': disabled }]"
    :style="[fieldWidthStyle(width), attrs.style as never]"
  >
    <div
      class="t-tag-input__box t-input"
      :data-size="resolvedSize"
      :aria-invalid="fieldAttrs()['aria-invalid'] as never"
      @mousedown="focusField"
    >
      <ul v-if="tags.length > 0" class="t-tag-input__tags" role="list">
        <li
          v-for="(tag, index) in tags"
          :key="`${index}:${tag}`"
          class="t-tag-input__tag"
          :class="{ 'is-invalid': !!problemOf(tag) }"
          :title="problemOf(tag) ?? (labelOf(tag) !== tag ? tag : undefined)"
          :data-tag="tag"
        >
          <span class="t-tag-input__text">{{ labelOf(tag) }}</span>
          <span v-if="problemOf(tag)" class="sr-only">{{ problemOf(tag) }}</span>
          <button
            type="button"
            class="t-tag-input__remove"
            :aria-label="fillText(words.removeItem, { name: labelOf(tag) })"
            :disabled="disabled"
            data-tag-remove
            @click="remove(index)"
          >
            <Icon icon="lucide:x" aria-hidden="true" />
          </button>
        </li>
      </ul>
      <input
        v-bind="fieldAttrs()"
        ref="field"
        class="t-tag-input__field"
        type="text"
        enterkeyhint="done"
        autocomplete="off"
        :value="draft"
        :placeholder="tags.length === 0 ? placeholder : undefined"
        :disabled="disabled"
        :aria-describedby="describedBy()"
        :data-full="full ? '' : undefined"
        @input="onInput"
        @keydown="onKeydown"
        @paste="onPaste"
        @blur="onBlur"
      />
    </div>
    <p v-if="message" :id="messageId" class="t-tag-input__message" role="alert" data-tag-message>{{ message }}</p>
  </div>
</template>

<style scoped>
.t-tag-input {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
/* The `.t-input` box, grown to hold its tags: a min height of the tier, a
   tag row 4px inside it. */
.t-tag-input__box.t-input {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  height: auto;
  min-height: var(--_fh);
  padding: 3px calc(var(--_fpx) - 4px);
  cursor: text;
}
.t-tag-input__box.t-input:focus-within {
  border-color: var(--tnzi-ai-focus-border);
  box-shadow: var(--tnzi-ai-focus-ring);
}
.t-tag-input__box.t-input[aria-invalid='true']:focus-within {
  border-color: var(--tnzi-ai-focus-border-error);
  box-shadow: var(--tnzi-ai-focus-ring-error);
}
.t-tag-input.is-disabled .t-tag-input__box {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-tag-input__tags {
  display: contents;
  margin: 0;
  padding: 0;
  list-style: none;
}
.t-tag-input__tag {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  max-width: 100%;
  height: calc(var(--_fh) - 10px);
  padding: 0 2px 0 8px;
  box-sizing: border-box;
  border-radius: var(--tnzi-ai-radius-inner);
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
  font-size: var(--tnzi-ai-font-size-sm);
  line-height: 1;
}
.t-tag-input__tag.is-invalid {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}
.t-tag-input__text {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  line-height: 1.35;
}
.t-tag-input__remove {
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  width: 16px;
  height: 16px;
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-inner);
  background: transparent;
  color: inherit;
  opacity: 0.6;
  cursor: pointer;
}
.t-tag-input__remove:hover:not(:disabled) {
  opacity: 1;
  background: var(--tnzi-ai-fill-ghost-hover);
}
.t-tag-input__remove:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: 0;
  opacity: 1;
}
.t-tag-input__remove :deep(svg) {
  width: 12px;
  height: 12px;
}
.t-tag-input__field {
  flex: 1 1 80px;
  min-width: 80px;
  height: calc(var(--_fh) - 8px);
  padding: 0 4px;
  border: none;
  outline: none;
  background: transparent;
  color: inherit;
  font: inherit;
}
.t-tag-input__field::placeholder {
  color: var(--tnzi-ai-text-tertiary);
}
.t-tag-input__message {
  margin: 0;
  color: var(--tnzi-ai-danger-text);
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 1.5;
}
</style>
