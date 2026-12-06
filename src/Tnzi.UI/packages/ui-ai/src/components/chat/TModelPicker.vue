<script setup lang="ts">
/**
 * @experimental
 * TModelPicker - the one control for picking an AI model and its thinking
 * effort, wherever a person picks one: the composer (`TComposerModelPicker`
 * is this one), a toolbar or prompt box, a settings row, a form.
 *
 * Two triggers (`variant`):
 * - `borderless` (default): a quiet text button "Model · Effort" with a
 *   chevron, for a composer, a toolbar or a prompt box;
 * - `bordered`: a form field in the `.t-select` look (the size tiers of the
 *   package's fields, `size`, `width`), filling its column by default, for a
 *   settings row or a form. Its menu is at least as wide as the field.
 *
 * The trigger reads "model · effort" ("Opus 5.5 · High"), or the model alone
 * when no effort is chosen, the model's default is chosen or the model offers
 * none. The menu opens toward `placement` (below by default) and flips to the
 * other side when there is no room. It lists the models, with a check on the
 * current one, then one "Thinking effort" row showing the chosen effort,
 * which opens a submenu of the efforts the current model offers. The row is
 * there whenever that model offers at least one level (`offersEffortChoice`
 * of `@tnzi/core/services/ai`, the rule every picker shares). Each effort is
 * a row: its name, "Default" beside the model's default, one line of what it
 * does, and a check on the chosen one. With a single model and no default
 * entry the menu is that list of efforts itself.
 *
 * Default entries, for a setting that may be left to the system:
 * - `defaultModelLabel` ("Default model", the consumer's words) puts that
 *   entry first in the model list; it stands for `modelValue` null and is
 *   what null or an unknown id shows. `defaultModelId` names the model it
 *   stands for: its name goes under the entry, and its efforts are offered
 *   while the entry is chosen. Without `defaultModelLabel`, null shows the
 *   first model, as the composer does.
 * - `effortDefault` puts "Model default" first in the effort list (a string
 *   replaces that label); it stands for `effort` null.
 * Choosing a default entry emits null.
 *
 * The submenu works as the account menu's do (`TUserMenu`, `menu-flyout.ts`):
 * with a mouse it flies out beside the menu, on a touch or narrow screen it
 * opens in place under a back row. Down / Up on the trigger open the menu at
 * the chosen row; Up / Down / Home / End move between rows; ArrowRight (or
 * Enter) on the effort row opens it with focus on the chosen effort;
 * ArrowLeft or Escape go back; Escape at the top closes the menu and gives
 * focus back to the trigger, and goes no further, so a dialog around the
 * picker stays open. Picking a model or an effort closes the menu.
 * On a touch or narrow screen every row is at least 44px tall.
 *
 * Efforts are runtime-native values. Claude Code's low / medium / high / xhigh /
 * max are named from the locale (`composer.effortNames`, with one line each in
 * `composer.effortHints`); any other value is shown as it is.
 */
import { computed, nextTick, ref, useId, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { useOverlayLayer } from '@tnzi/ui/headless'
import {
  effortChoicesOf,
  modelChoiceName,
  resolveChosenEffort,
  resolveChosenModel,
  type ModelChoiceOption,
} from '@tnzi/core/services/ai'
import TPopoverMenu from '../overlay/TPopoverMenu.vue'
import TMenuPanel from '../overlay/TMenuPanel.vue'
import { opensSubmenu, resolveMenuLevel } from '../overlay/user-menu'
import { useMenuFlyout } from '../overlay/menu-flyout'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { fieldWidthStyle, type FieldWidth } from '../controls/field-width'
import { formatAiMessage, useAiI18n } from '../../i18n/index'

/** A model the picker offers (`ChatModelDto` is one). */
export type ModelPickerOption = ModelChoiceOption

const props = withDefaults(
  defineProps<{
    models: ReadonlyArray<ModelPickerOption>
    /** The selected model id. Null: the default entry when there is one, else the first model. */
    modelValue?: string | null
    /** The selected effort (`v-model:effort`). Null: the model's default, or none chosen. */
    effort?: string | null
    /** `borderless`: a text button (composer, toolbar). `bordered`: a form field (settings row, form). */
    variant?: 'borderless' | 'bordered'
    /** Offer a default model entry first, with this label; it stands for null. */
    defaultModelLabel?: string | null
    /** The model the default entry stands for: named under the entry, its efforts offered while it is chosen. */
    defaultModelId?: string | null
    /** Offer "Model default" first in the efforts (a string replaces the label); it stands for null. */
    effortDefault?: boolean | string
    /** Which way the menu opens; it flips when there is no room. */
    placement?: 'top' | 'bottom'
    /** Which edge of the trigger the menu lines up with (default: left for `bordered`, right for `borderless`). */
    align?: 'left' | 'right'
    /** `bordered`: the field's tier (its scope's when unset). */
    size?: ControlSize
    /** `bordered`: a named width, px or a CSS length (default: its column's width). */
    width?: FieldWidth
    /** Accessible name of the picker (default the localised "Model"). */
    label?: string
    disabled?: boolean
  }>(),
  {
    modelValue: null,
    effort: null,
    variant: 'borderless',
    defaultModelLabel: null,
    defaultModelId: null,
    effortDefault: false,
    placement: 'bottom',
    align: undefined,
    size: undefined,
    width: undefined,
    label: undefined,
    disabled: false,
  },
)

const emit = defineEmits<{
  'update:modelValue': [modelId: string | null]
  'update:effort': [effort: string | null]
}>()

const t = useAiI18n()
const open = ref(false)
const resolvedSize = useControlSize(() => props.size)
const bordered = computed(() => props.variant === 'bordered')

/** The id of the default rows: no model id or effort value has this prefix-free shape. */
const MODEL_DEFAULT_ID = 'model-default'
const EFFORT_DEFAULT_ID = 'effort-default'

const hasModelDefault = computed(() => !!props.defaultModelLabel)
const hasEffortDefault = computed(() => props.effortDefault !== false)

const modelById = (id: string | null | undefined) => (id ? (props.models.find((m) => m.id === id) ?? null) : null)

/** The chosen model; null while the default entry is chosen. */
const current = computed(() => resolveChosenModel(props.models, props.modelValue, hasModelDefault.value))
/** The model whose efforts are offered: the chosen one, or the one the default entry stands for. */
const effortModel = computed(() => current.value ?? (hasModelDefault.value ? modelById(props.defaultModelId) : null))
const efforts = computed(() => effortChoicesOf(effortModel.value))
const chosenEffort = computed(() => resolveChosenEffort(effortModel.value, props.effort))

const effortName = (value: string) => t.value.composer.effortNames[value] ?? value
const effortDefaultLabel = computed(() =>
  typeof props.effortDefault === 'string' && props.effortDefault ? props.effortDefault : t.value.composer.effortModelDefault,
)
const pickerLabel = computed(() => props.label || t.value.composer.model)

const modelText = computed(() => (current.value ? modelChoiceName(current.value) : (props.defaultModelLabel ?? '')))
const triggerText = computed(() =>
  chosenEffort.value ? `${modelText.value} · ${effortName(chosenEffort.value)}` : modelText.value,
)

/* ---- The menu as a tree: models, and the effort row whose children are the efforts ---- */

/** The id of the "Thinking effort" row. Model and effort rows are prefixed, so none can clash with it. */
const EFFORT_MENU_ID = 'effort'

interface PickerNode {
  readonly id: string
  readonly kind: 'model' | 'effort-menu' | 'effort'
  /** The model id or the effort value; null for a default entry. */
  readonly value: string | null
  readonly children?: ReadonlyArray<PickerNode>
}

const effortNodes = computed<PickerNode[]>(() => {
  if (!efforts.value.length) return []
  const rows: PickerNode[] = efforts.value.map((value) => ({ id: `effort:${value}`, kind: 'effort', value }))
  return hasEffortDefault.value ? [{ id: EFFORT_DEFAULT_ID, kind: 'effort', value: null }, ...rows] : rows
})

const modelNodes = computed<PickerNode[]>(() => {
  const rows: PickerNode[] = props.models.map((m) => ({ id: `model:${m.id}`, kind: 'model', value: m.id }))
  return hasModelDefault.value ? [{ id: MODEL_DEFAULT_ID, kind: 'model', value: null }, ...rows] : rows
})

/* One model and efforts: the menu is the effort list itself, a submenu of one row would be a detour. */
const listsModels = computed(() => modelNodes.value.length > 1 || !effortNodes.value.length)

const tree = computed<PickerNode[]>(() => {
  if (!listsModels.value) return effortNodes.value
  if (!effortNodes.value.length) return modelNodes.value
  return [...modelNodes.value, { id: EFFORT_MENU_ID, kind: 'effort-menu', value: null, children: effortNodes.value }]
})

/* ---- Submenu: in place ---- */

const path = ref<string[]>([])
const level = computed(() => resolveMenuLevel(tree.value, path.value))
const inSubmenu = computed(() => level.value.trail.length > 0)

/* ---- Submenu: beside the menu ---- */

const host = ref<HTMLDivElement | null>(null)
const triggerEl = ref<HTMLButtonElement | null>(null)
const flyoutPanel = ref<InstanceType<typeof TMenuPanel> | null>(null)
const flyoutEl = computed<HTMLElement | null>(() => (flyoutPanel.value?.$el as HTMLElement | undefined) ?? null)
const flyoutDomId = `t-model-picker-sub-${useId()}`

function rowsIn(container: Element | null | undefined): HTMLElement[] {
  return Array.from(container?.querySelectorAll<HTMLElement>('[data-picker-item]:not([disabled])') ?? [])
}

/** The menu's own rows, without the fly-out's. */
function menuRows(): HTMLElement[] {
  return rowsIn(host.value?.querySelector('.t-popover-menu')).filter((el) => !flyoutEl.value?.contains(el))
}

const itemElement = (id: string) => menuRows().find((el) => el.dataset.pickerItem === id) ?? null

const flyout = useMenuFlyout({ menuOpen: open, panel: flyoutEl, itemElement })
const flyoutOpen = computed(() => flyout.openId.value === EFFORT_MENU_ID && effortNodes.value.length > 0)

/* Closing the menu returns it to the top; a model without efforts has no submenu to stay in. */
watch(open, (isOpen) => {
  if (!isOpen) path.value = []
})
watch(effortNodes, (nodes) => {
  if (nodes.length) return
  path.value = []
  flyout.close()
})

/* ---- Rows ---- */

interface ModelRow {
  readonly name: string
  readonly description: string | null
  readonly checked: boolean
}

function modelRow(node: PickerNode): ModelRow {
  if (node.value === null) {
    const standsFor = modelById(props.defaultModelId)
    return {
      name: props.defaultModelLabel ?? '',
      description: standsFor ? modelChoiceName(standsFor) : null,
      checked: current.value === null,
    }
  }
  const model = modelById(node.value)
  return {
    name: model ? modelChoiceName(model) : node.value,
    description: model?.description ?? null,
    checked: node.value === current.value?.id,
  }
}

interface EffortRow {
  readonly id: string
  readonly value: string | null
  readonly name: string
  readonly hint: string | null
  readonly isDefault: boolean
  readonly checked: boolean
}

function effortRow(node: PickerNode): EffortRow {
  if (node.value === null) {
    const fallback = effortModel.value?.defaultEffort
    return {
      id: node.id,
      value: null,
      name: effortDefaultLabel.value,
      hint: fallback && efforts.value.includes(fallback) ? effortName(fallback) : null,
      isDefault: false,
      checked: chosenEffort.value === null,
    }
  }
  return {
    id: node.id,
    value: node.value,
    name: effortName(node.value),
    hint: t.value.composer.effortHints[node.value] ?? null,
    isDefault: node.value === effortModel.value?.defaultEffort,
    checked: node.value === chosenEffort.value,
  }
}

const flyoutRows = computed(() => (flyoutOpen.value ? effortNodes.value.map(effortRow) : []))

/** What the effort row shows on its right: the chosen effort, or "Model default" when that entry is chosen. */
const effortRowValue = computed(() => {
  if (chosenEffort.value) return effortName(chosenEffort.value)
  return hasEffortDefault.value ? effortDefaultLabel.value : null
})

const menuLabel = computed(() => {
  if (inSubmenu.value) return undefined
  return listsModels.value ? pickerLabel.value : t.value.composer.effort
})

/* ---- Menu size ---- */

const MENU_WIDTH = 260
const MENU_MAX_WIDTH = 320
const WINDOW_EDGE = 16
const menuWidth = ref(MENU_WIDTH)
const menuAlign = computed(() => props.align ?? (bordered.value ? 'left' : 'right'))

/* A field's menu is at least as wide as the field, inside the window. */
function measureMenu(): void {
  if (!bordered.value) {
    menuWidth.value = MENU_WIDTH
    return
  }
  const available = typeof window === 'undefined' ? Number.POSITIVE_INFINITY : window.innerWidth - WINDOW_EDGE
  menuWidth.value = Math.min(Math.max(triggerEl.value?.offsetWidth ?? 0, MENU_WIDTH), available)
}

/* ---- Actions ---- */

/** A click from a key (Enter / Space on a button) has no pointer position. */
const fromKeyboard = (event: MouseEvent): boolean => event.detail === 0

/* The checked row when there is one, as a native select does; else the first after the back row. */
function focusFirstIn(container: Element | null | undefined, rows = rowsIn(container)): void {
  const target =
    rows.find((el) => el.getAttribute('aria-checked') === 'true') ??
    rows.find((el) => el.dataset.pickerItem !== '__back') ??
    rows[0]
  target?.focus()
}

function show(focusChosen: boolean): void {
  if (props.disabled) return
  measureMenu()
  open.value = true
  if (focusChosen) void nextTick(() => focusFirstIn(null, menuRows()))
}

function toggle(): void {
  if (open.value) open.value = false
  else show(false)
}

function onTriggerKeydown(event: KeyboardEvent): void {
  if (open.value || event.isComposing || (event.key !== 'ArrowDown' && event.key !== 'ArrowUp')) return
  event.preventDefault()
  show(true)
}

function chooseModel(id: string | null): void {
  open.value = false
  const chosen = current.value?.id ?? null
  if (id !== chosen) emit('update:modelValue', id)
}

function chooseEffort(value: string | null): void {
  open.value = false
  if (value !== chosenEffort.value) emit('update:effort', value)
}

async function openEffortMenu(moveFocus: boolean): Promise<void> {
  if (flyout.flies()) {
    flyout.openNow(EFFORT_MENU_ID)
    if (!moveFocus) return
    await nextTick()
    flyout.place()
    await nextTick()
    focusFirstIn(flyoutEl.value)
    return
  }
  flyout.close()
  path.value = [EFFORT_MENU_ID]
  if (moveFocus) void nextTick(() => focusFirstIn(null, menuRows()))
}

function activate(node: PickerNode, event: MouseEvent): void {
  if (opensSubmenu(node)) void openEffortMenu(fromKeyboard(event))
  else if (node.kind === 'model') chooseModel(node.value)
  else chooseEffort(node.value)
}

const focusEffortRow = () => void nextTick(() => itemElement(EFFORT_MENU_ID)?.focus())

/* Back one level: out of the fly-out to its row, or up from the level opened in place. Never the whole menu. */
function stepBack(): boolean {
  if (flyoutOpen.value) {
    flyout.close()
    focusEffortRow()
    return true
  }
  if (path.value.length) {
    path.value = []
    focusEffortRow()
    return true
  }
  return false
}

function moveFocus(rows: HTMLElement[], key: string): void {
  if (!rows.length) return
  const at = rows.indexOf(document.activeElement as HTMLElement)
  const next =
    key === 'Home' ? 0
      : key === 'End' ? rows.length - 1
        : key === 'ArrowDown' ? (at + 1) % rows.length
          : (at <= 0 ? rows.length : at) - 1
  rows[next]!.focus()
}

function onMenuKeydown(event: KeyboardEvent): void {
  if (event.isComposing) return
  const target = event.target instanceof HTMLElement ? event.target : null
  const inFlyout = !!target && !!flyoutEl.value?.contains(target)
  if (['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(event.key)) {
    event.preventDefault()
    moveFocus(inFlyout ? rowsIn(flyoutEl.value) : menuRows(), event.key)
    return
  }
  if (event.key === 'ArrowLeft') {
    if ((inFlyout || !flyoutOpen.value) && stepBack()) event.preventDefault()
    return
  }
  if (event.key === 'ArrowRight' && target?.dataset.pickerItem === EFFORT_MENU_ID && !inFlyout) {
    event.preventDefault()
    void openEffortMenu(true)
  }
}

/* Escape goes back a level while one is open, else closes the menu and gives focus back to the
   trigger. It goes through the page's overlay stack for as long as the menu is open, so a dialog
   or drawer around the picker does not take it too. */
useOverlayLayer(() => open.value, {
  onEscape: () => {
    if (stepBack()) return
    open.value = false
    void nextTick(() => triggerEl.value?.focus())
  },
  root: () => host.value,
})
</script>

<template>
  <div
    ref="host"
    class="t-model-picker"
    :class="bordered ? 't-model-picker--bordered' : 't-model-picker--borderless'"
    :style="bordered ? fieldWidthStyle(width) : undefined"
    :data-width="bordered && width !== undefined ? '' : undefined"
  >
    <button
      ref="triggerEl"
      type="button"
      class="t-model-picker__trigger"
      :class="{ 't-select': bordered }"
      :data-size="bordered ? resolvedSize : undefined"
      :disabled="disabled"
      :aria-label="`${pickerLabel}: ${triggerText}`"
      aria-haspopup="menu"
      :aria-expanded="open"
      @click="toggle"
      @keydown="onTriggerKeydown"
    >
      <span class="t-model-picker__name">{{ triggerText }}</span>
      <Icon v-if="!bordered" icon="lucide:chevron-down" class="t-model-picker__chevron" />
    </button>
    <TPopoverMenu
      v-model="open"
      class="t-model-picker__menu"
      :placement="placement"
      :align="menuAlign"
      :width="menuWidth"
      :max-width="Math.max(menuWidth, MENU_MAX_WIDTH)"
      :label="menuLabel"
      @pointerdown="flyout.onMenuPointerDown"
      @pointerenter="flyout.onMenuEnter"
      @pointermove="flyout.onMenuMove"
      @pointerleave="flyout.onMenuLeave"
      @keydown="onMenuKeydown"
    >
      <template v-if="inSubmenu">
        <button
          type="button"
          class="t-popover-menu__item t-model-picker__item t-model-picker__back"
          role="menuitem"
          data-picker-item="__back"
          :aria-label="formatAiMessage(t.account.backTo, { label: t.composer.effort })"
          @click="stepBack"
        >
          <Icon icon="lucide:chevron-left" />
          <span class="t-model-picker__item-name">{{ t.composer.effort }}</span>
        </button>
        <div class="t-popover-menu__sep" />
      </template>

      <template v-for="node in level.items" :key="node.id">
        <button
          v-if="node.kind === 'model'"
          type="button"
          role="menuitemradio"
          class="t-popover-menu__item t-model-picker__item"
          :aria-checked="modelRow(node).checked"
          :data-picker-item="node.id"
          @click="activate(node, $event)"
          @pointerenter="flyout.onRowEnter(null, $event)"
        >
          <span class="t-model-picker__item-text">
            <span class="t-model-picker__item-name">{{ modelRow(node).name }}</span>
            <span v-if="modelRow(node).description" class="t-model-picker__item-desc">{{ modelRow(node).description }}</span>
          </span>
          <Icon v-if="modelRow(node).checked" icon="lucide:check" class="t-popover-menu__item-check" />
        </button>

        <template v-else-if="node.kind === 'effort-menu'">
          <div class="t-popover-menu__sep" />
          <button
            type="button"
            role="menuitem"
            class="t-popover-menu__item t-model-picker__item"
            :class="{ 't-model-picker__item--open': flyoutOpen }"
            aria-haspopup="menu"
            :aria-expanded="flyoutOpen"
            :aria-controls="flyoutOpen ? flyoutDomId : undefined"
            :data-picker-item="node.id"
            data-effort-row
            @click="activate(node, $event)"
            @pointerenter="flyout.onRowEnter(node.id, $event)"
            @pointerleave="flyout.onRowLeave(node.id, $event)"
          >
            <span class="t-model-picker__item-name t-model-picker__item-grow">{{ t.composer.effort }}</span>
            <span v-if="effortRowValue" class="t-popover-menu__item-value">{{ effortRowValue }}</span>
            <Icon class="t-popover-menu__item-hint" icon="lucide:chevron-right" />
          </button>
        </template>

        <button
          v-else
          type="button"
          role="menuitemradio"
          class="t-popover-menu__item t-model-picker__item"
          :aria-checked="effortRow(node).checked"
          :data-picker-item="node.id"
          :data-value="node.value ?? ''"
          @click="activate(node, $event)"
        >
          <span class="t-model-picker__item-text">
            <span class="t-model-picker__item-name">
              {{ effortRow(node).name
              }}<span v-if="effortRow(node).isDefault" class="t-model-picker__default">{{ t.composer.effortDefault }}</span>
            </span>
            <span v-if="effortRow(node).hint" class="t-model-picker__item-desc">{{ effortRow(node).hint }}</span>
          </span>
          <Icon v-if="effortRow(node).checked" icon="lucide:check" class="t-popover-menu__item-check" />
        </button>
      </template>

      <!-- The fly-out: inside the menu in the DOM, so the pointer moving into it never
           leaves the menu; `position: fixed` puts it beside the menu on screen. -->
      <TMenuPanel
        v-if="flyoutOpen"
        :id="flyoutDomId"
        ref="flyoutPanel"
        class="t-model-picker__flyout t-ai-scroll"
        :class="{ 't-model-picker__flyout--placing': !flyout.placed.value }"
        :keyboard="false"
        :aria-label="t.composer.effort"
        @pointerenter="flyout.onFlyoutEnter"
      >
        <button
          v-for="row in flyoutRows"
          :key="row.id"
          type="button"
          role="menuitemradio"
          class="t-popover-menu__item t-model-picker__item"
          :aria-checked="row.checked"
          :data-picker-item="row.id"
          :data-value="row.value ?? ''"
          @click="chooseEffort(row.value)"
        >
          <span class="t-model-picker__item-text">
            <span class="t-model-picker__item-name">
              {{ row.name
              }}<span v-if="row.isDefault" class="t-model-picker__default">{{ t.composer.effortDefault }}</span>
            </span>
            <span v-if="row.hint" class="t-model-picker__item-desc">{{ row.hint }}</span>
          </span>
          <Icon v-if="row.checked" icon="lucide:check" class="t-popover-menu__item-check" />
        </button>
      </TMenuPanel>
    </TPopoverMenu>
  </div>
</template>

<style scoped>
.t-model-picker {
  position: relative;
}
.t-model-picker--borderless {
  display: inline-flex;
}
/* No weight of its own: a page's layout class on the field sets its width. */
:where(.t-model-picker--bordered) {
  display: block;
  width: 100%;
  min-width: 0;
}
.t-model-picker--borderless .t-model-picker__trigger {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 32px;
  max-width: 220px;
  padding: 0 8px 0 10px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  font-family: inherit;
  font-size: var(--tnzi-ai-font-size-sm);
  cursor: pointer;
}
.t-model-picker--borderless .t-model-picker__trigger:hover:not(:disabled) {
  background: var(--tnzi-ai-hover);
  color: var(--tnzi-ai-text);
}
.t-model-picker--borderless .t-model-picker__trigger:disabled {
  cursor: default;
  opacity: 0.6;
}
.t-model-picker--bordered .t-model-picker__trigger {
  display: block;
  text-align: left;
}
.t-model-picker__name {
  display: block;
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.t-model-picker__chevron {
  flex-shrink: 0;
  font-size: var(--tnzi-ai-control-icon-size-tiny);
}
/* A two-line row (name + description) needs more than the menu's 32px row
   (qualified so it outranks the menu's own item rule). */
.t-model-picker .t-popover-menu__item.t-model-picker__item {
  height: auto;
  min-height: var(--tnzi-ai-row-height-sm);
  padding-top: 6px;
  padding-bottom: 6px;
}
.t-model-picker__item-text {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
  text-align: left;
}
.t-model-picker__item-name {
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.t-model-picker__item-grow {
  flex: 1;
  min-width: 0;
  text-align: left;
}
.t-model-picker__item-desc {
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 1.4;
  color: var(--tnzi-ai-text-tertiary);
}
.t-model-picker__default {
  margin-left: 6px;
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text-tertiary);
}
/* The row whose fly-out is open keeps the hover fill, so the fly-out reads as
   coming out of it while the pointer is over the fly-out. */
.t-model-picker .t-popover-menu__item.t-model-picker__item--open {
  background: var(--tnzi-ai-fill-ghost-hover);
}
/* The fly-out: the menu's own panel, on the popover layer, placed by
   `menu-flyout.ts`. */
.t-model-picker__flyout {
  position: fixed;
  top: 0;
  left: 0;
  z-index: var(--tnzi-ai-z-popover, 2000);
  min-width: 240px;
  max-width: 300px;
  max-height: calc(100vh - 16px);
  overflow-y: auto;
}
.t-model-picker__flyout--placing {
  visibility: hidden;
}
/* Touch targets on a touch or narrow screen. */
@media (max-width: 767px), (pointer: coarse) {
  .t-model-picker .t-popover-menu__item.t-model-picker__item {
    min-height: 44px;
  }
}
</style>
