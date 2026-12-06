import { describe, expect, it } from 'vitest';
import {
  effortChoicesOf,
  modelChoiceName,
  offersEffortChoice,
  resolveChosenEffort,
  resolveChosenModel,
} from '../../src/services/ai/model-choice';

const models = [
  { id: 'opus', displayName: 'Opus 5.5', efforts: ['low', 'high'], defaultEffort: 'high' },
  { id: 'one', displayName: '', efforts: ['on'] },
  { id: 'plain' },
];

describe('model choice rules', () => {
  it('names a model by its display name, else its id', () => {
    expect(modelChoiceName(models[0]!)).toBe('Opus 5.5');
    expect(modelChoiceName(models[1]!)).toBe('one');
  });

  it('chooses the model by id; null or unknown is the default entry when there is one, else the first model', () => {
    expect(resolveChosenModel(models, 'plain')?.id).toBe('plain');
    expect(resolveChosenModel(models, null)?.id).toBe('opus');
    expect(resolveChosenModel(models, 'gone')?.id).toBe('opus');
    expect(resolveChosenModel(models, null, true)).toBeNull();
    expect(resolveChosenModel(models, 'gone', true)).toBeNull();
    expect(resolveChosenModel(models, 'one', true)?.id).toBe('one');
    expect(resolveChosenModel([], null)).toBeNull();
  });

  it('offers the effort choice whenever a model has at least one level, with or without a default', () => {
    expect(offersEffortChoice(models[0])).toBe(true);
    expect(offersEffortChoice(models[1])).toBe(true);
    expect(offersEffortChoice(models[2])).toBe(false);
    expect(offersEffortChoice({ id: 'x', efforts: [] })).toBe(false);
    expect(offersEffortChoice(null)).toBe(false);
  });

  it('lists efforts as a copy', () => {
    const list = effortChoicesOf(models[0]);
    list.push('max');
    expect(models[0]!.efforts).toEqual(['low', 'high']);
    expect(effortChoicesOf(undefined)).toEqual([]);
  });

  it('shows an effort as chosen only when the model offers it', () => {
    expect(resolveChosenEffort(models[0], 'low')).toBe('low');
    expect(resolveChosenEffort(models[0], 'max')).toBeNull();
    expect(resolveChosenEffort(models[0], null)).toBeNull();
    expect(resolveChosenEffort(null, 'low')).toBeNull();
  });
});
