<script setup lang="ts">
/**
 * @experimental
 * TNavGroupDialog - name and icon of a nav group the person makes or edits
 * (`TChatApp`'s `nav-group-create` / `nav-group-edit`).
 *
 * A name field and a `TIconPicker` of the icons the page passes. Create (or
 * Save, with `editing`) emits `submit` with the trimmed name and the chosen
 * icon (the first one when none was chosen), and leaves closing to the page,
 * which knows whether storing it worked; the button is off while the name is
 * empty. It knows nothing about languages: a page that keeps a group's name
 * per language passes the current one in and stores what comes out.
 *
 * Each opening starts from `label` and `icon`.
 *
 * @example
 * ```vue
 * <TNavGroupDialog v-model="open" :icons="icons" :label="group?.label" :icon="group?.icon"
 *   :editing="!!group" @submit="save" />
 * ```
 */
import { computed, ref, watch } from 'vue'
import TDialog from '../overlay/TDialog.vue'
import TDialogActions from '../overlay/TDialogActions.vue'
import TField from '../controls/TField.vue'
import TInput from '../controls/TInput.vue'
import TIconPicker from '../controls/TIconPicker.vue'
import { iconOptionsOf, type IconPickerOption } from '../controls/icon-options'
import { useAiI18n } from '../../i18n/index'

export interface NavGroupDraft {
  readonly label: string
  readonly icon: string
}

const props = withDefaults(
  defineProps<{
    /** The icons to choose from: iconify names, or `{ value, label }`. */
    icons: readonly (string | IconPickerOption)[]
    /** The name the field starts with. */
    label?: string
    /** The icon chosen when it opens; the first of `icons` when unset. */
    icon?: string | null
    /** An existing group: "Edit group" and Save, instead of "New group" and Create. */
    editing?: boolean
    /** The title, in place of "New group" / "Edit group". */
    title?: string
    /** Storing is in progress: the dialog stays open and the button spins. */
    loading?: boolean
    /** The longest name, in characters. */
    maxLength?: number
  }>(),
  { label: '', icon: null, editing: false, title: '', loading: false, maxLength: 40 },
)

const open = defineModel<boolean>({ default: false })
const emit = defineEmits<{ submit: [draft: NavGroupDraft] }>()

const t = useAiI18n()
const name = ref('')
const chosen = ref<string | null>(null)
const firstIcon = computed(() => iconOptionsOf(props.icons)[0]?.value ?? '')

watch(
  open,
  (isOpen) => {
    if (!isOpen) return
    name.value = props.label
    chosen.value = props.icon || firstIcon.value || null
  },
  { immediate: true },
)

const trimmed = computed(() => name.value.trim())

function submit(): void {
  if (!trimmed.value || props.loading) return
  emit('submit', { label: trimmed.value, icon: chosen.value || firstIcon.value })
}
</script>

<template>
  <TDialog
    v-model="open"
    :title="title || (editing ? t.sidebar.editGroupTitle : t.sidebar.newGroupTitle)"
    size="sm"
    :busy="loading"
    data-nav-group-dialog
  >
    <form class="t-nav-group-dialog" @submit.prevent="submit">
      <TField :label="t.sidebar.groupName">
        <TInput v-model="name" :maxlength="maxLength" autocomplete="off" data-nav-group-name />
      </TField>
      <div v-if="icons.length" class="t-nav-group-dialog__icons">
        <span class="t-nav-group-dialog__label" aria-hidden="true">{{ t.sidebar.groupIcon }}</span>
        <TIconPicker v-model="chosen" :icons="icons" :label="t.sidebar.groupIcon" />
      </div>
      <!-- Enter in the name field submits. -->
      <button type="submit" hidden tabindex="-1" aria-hidden="true" />
    </form>
    <template #footer>
      <TDialogActions
        :confirm-text="editing ? t.sidebar.saveGroup : t.sidebar.createGroup"
        :confirm-disabled="!trimmed"
        :loading="loading"
        @confirm="submit"
      />
    </template>
  </TDialog>
</template>

<style scoped>
.t-nav-group-dialog {
  display: flex;
  flex-direction: column;
  gap: 16px;
}
.t-nav-group-dialog__icons {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
/* The same look as a TField label. */
.t-nav-group-dialog__label {
  font-size: var(--tnzi-ai-font-size-sm);
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
</style>
