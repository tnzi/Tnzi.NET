/**
 * The rules of a model picker: which model and which thinking effort it shows
 * as chosen, and when it offers the effort choice at all.
 *
 * Every picker of the ecosystem (`@tnzi/ui-ai`'s `TModelPicker` and the
 * composer's picker built on it, `@tnzi/mobile`'s `TMobileModelPicker`) reads
 * them from here, so a phone and a web page never disagree about whether a
 * model's efforts are offered.
 */

/** A model a picker offers; `ChatModelDto` is one. */
export interface ModelChoiceOption {
  id: string;
  /** Shown name; the id when empty. */
  displayName?: string | null;
  /** One line under the name in the list. */
  description?: string | null;
  /** The reasoning efforts this model offers (runtime-native values, in display order); none: no effort choice. */
  efforts?: ReadonlyArray<string> | null;
  /** The model's default effort, marked in the effort list. */
  defaultEffort?: string | null;
}

/** The name a picker shows for a model: its display name, else its id. */
export function modelChoiceName(model: ModelChoiceOption): string {
  return model.displayName || model.id;
}

/**
 * The model a picker shows as chosen. With a "default" entry (`hasDefault`),
 * null or an unknown id is that entry and this returns null; without one it
 * is the first model (null only when there are none).
 */
export function resolveChosenModel<M extends ModelChoiceOption>(
  models: ReadonlyArray<M>,
  modelId: string | null | undefined,
  hasDefault = false,
): M | null {
  const found = modelId ? models.find((m) => m.id === modelId) : undefined;
  if (found) return found;
  return hasDefault ? null : (models[0] ?? null);
}

/** The efforts a model offers, in display order (empty when none, or no model). */
export function effortChoicesOf(model: ModelChoiceOption | null | undefined): string[] {
  return [...(model?.efforts ?? [])];
}

/**
 * Whether a picker offers the thinking effort choice for a model: whenever it
 * offers at least one level. A model without a default effort is no exception
 * (nothing is preselected then), and neither is a model with a single level.
 */
export function offersEffortChoice(model: ModelChoiceOption | null | undefined): boolean {
  return effortChoicesOf(model).length >= 1;
}

/** The effort a picker shows as chosen: `effort` when the model offers it, else null (none chosen, or the model's default). */
export function resolveChosenEffort(
  model: ModelChoiceOption | null | undefined,
  effort: string | null | undefined,
): string | null {
  return effort && effortChoicesOf(model).includes(effort) ? effort : null;
}
