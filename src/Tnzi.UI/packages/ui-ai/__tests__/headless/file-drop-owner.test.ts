import { describe, it, expect, vi, afterEach, beforeEach } from 'vitest';
import { effectScope, nextTick, ref } from 'vue';
import {
  FILE_DRAG_IDLE_MS,
  isFileDrag,
  registerFileDropZone,
  useFileDropZone,
} from '../../src/headless/file-drop-owner';
import { useComposerAttachments } from '../../src/headless/useComposerAttachments';

interface FakeTransfer {
  types: string[];
  files: File[];
  dropEffect: string;
}

/** A drag event as the browser dispatches it: bubbling, cancelable, composed, with a data transfer. */
function drag(type: string, target: EventTarget, content: { files?: File[]; types?: string[] } = {}) {
  const files = content.files ?? [];
  const transfer: FakeTransfer = {
    types: content.types ?? ['Files'],
    files,
    dropEffect: 'none',
  };
  const event = new Event(type, { bubbles: true, cancelable: true, composed: true });
  Object.defineProperty(event, 'dataTransfer', { value: transfer });
  target.dispatchEvent(event);
  return { event, transfer };
}

const file = (name = 'a.txt') => new File(['x'], name, { type: 'text/plain' });

let cleanups: Array<() => void> = [];

function zone(element: Element, extra: { enabled?: () => boolean } = {}) {
  const onFiles = vi.fn();
  const over: boolean[] = [];
  const unregister = registerFileDropZone(element, {
    onFiles,
    enabled: extra.enabled,
    onOverChange: (value) => over.push(value),
  });
  cleanups = [...cleanups, unregister];
  return { onFiles, over, unregister, isOver: () => over[over.length - 1] === true };
}

/** window > outer (a whole-page drop area) > composer > textarea, plus a sibling outside both. */
function layout() {
  const outer = document.createElement('div');
  const composer = document.createElement('div');
  const textarea = document.createElement('textarea');
  const outside = document.createElement('div');
  composer.appendChild(textarea);
  outer.appendChild(composer);
  document.body.append(outer, outside);
  cleanups = [...cleanups, () => outer.remove(), () => outside.remove()];
  return { outer, composer, textarea, outside };
}

beforeEach(() => {
  globalThis.URL.createObjectURL = vi.fn(() => 'blob:mock');
  globalThis.URL.revokeObjectURL = vi.fn();
});

afterEach(() => {
  for (const cleanup of cleanups) cleanup();
  cleanups = [];
  vi.useRealTimers();
});

describe('isFileDrag', () => {
  it('is true only for drags that carry files', () => {
    const div = document.createElement('div');
    expect(isFileDrag(drag('dragover', div).event as DragEvent)).toBe(true);
    expect(isFileDrag(drag('dragover', div, { types: ['text/plain'] }).event as DragEvent)).toBe(false);
    expect(isFileDrag(new Event('dragover') as DragEvent)).toBe(false);
  });
});

describe('registerFileDropZone', () => {
  it('nested zones: the innermost one takes the drop and the enclosing one does not', () => {
    const { outer, composer, textarea } = layout();
    const page = zone(outer);
    const box = zone(composer);
    const dropped = file();

    drag('dragenter', textarea);
    drag('dragover', textarea);
    expect(box.isOver()).toBe(true);
    expect(page.over).toEqual([]);

    const { event } = drag('drop', textarea, { files: [dropped] });
    expect(box.onFiles).toHaveBeenCalledTimes(1);
    expect(box.onFiles.mock.calls[0][0]).toEqual([dropped]);
    expect(page.onFiles).not.toHaveBeenCalled();
    expect(event.defaultPrevented).toBe(true);
    expect(box.isOver()).toBe(false);
  });

  it('the enclosing zone takes a drop outside the inner one', () => {
    const { outer, composer } = layout();
    const page = zone(outer);
    const box = zone(composer);

    drag('dragenter', outer);
    expect(page.isOver()).toBe(true);
    drag('drop', outer, { files: [file()] });
    expect(page.onFiles).toHaveBeenCalledTimes(1);
    expect(box.onFiles).not.toHaveBeenCalled();
  });

  it('the over state moves to the zone under the pointer, only one at a time', () => {
    const { outer, composer, textarea } = layout();
    const page = zone(outer);
    const box = zone(composer);

    drag('dragenter', outer);
    drag('dragenter', textarea);
    drag('dragleave', outer);
    expect(page.over).toEqual([true, false]);
    expect(box.over).toEqual([true]);

    drag('dragenter', outer);
    drag('dragleave', textarea);
    expect(box.over).toEqual([true, false]);
    expect(page.over).toEqual([true, false, true]);
  });

  it('moving between a zone\'s children does not flicker', () => {
    const { composer, textarea } = layout();
    const box = zone(composer);

    drag('dragenter', composer);
    drag('dragenter', textarea);
    drag('dragleave', composer);
    drag('dragenter', composer);
    drag('dragleave', textarea);
    expect(box.over).toEqual([true]);

    // Leaving the last entered element (the window, or Escape) ends the drag.
    drag('dragleave', composer);
    expect(box.over).toEqual([true, false]);
  });

  it('a file dragged over no zone is refused, and a drop there is cancelled without handing files to anyone', () => {
    const { outside, composer } = layout();
    const box = zone(composer);

    const over = drag('dragover', outside);
    expect(over.event.defaultPrevented).toBe(true);
    expect(over.transfer.dropEffect).toBe('none');
    expect(box.over).toEqual([]);

    const { event } = drag('drop', outside, { files: [file()] });
    expect(event.defaultPrevented).toBe(true);
    expect(box.onFiles).not.toHaveBeenCalled();
  });

  it('accepts the drag over a zone with the copy effect', () => {
    const { composer } = layout();
    zone(composer);
    const { event, transfer } = drag('dragover', composer);
    expect(event.defaultPrevented).toBe(true);
    expect(transfer.dropEffect).toBe('copy');
  });

  it('ignores drags that carry no files (a text selection)', () => {
    const { composer } = layout();
    const box = zone(composer);

    const over = drag('dragover', composer, { types: ['text/plain'] });
    expect(over.event.defaultPrevented).toBe(false);
    const drop = drag('drop', composer, { types: ['text/plain'] });
    expect(drop.event.defaultPrevented).toBe(false);
    expect(box.over).toEqual([]);
    expect(box.onFiles).not.toHaveBeenCalled();
  });

  it('a disabled zone is skipped, so the zone around it takes the drop', () => {
    const { outer, composer } = layout();
    let enabled = false;
    const page = zone(outer);
    const box = zone(composer, { enabled: () => enabled });

    drag('dragover', composer);
    expect(page.isOver()).toBe(true);
    drag('drop', composer, { files: [file()] });
    expect(page.onFiles).toHaveBeenCalledTimes(1);
    expect(box.onFiles).not.toHaveBeenCalled();

    enabled = true;
    drag('drop', composer, { files: [file()] });
    expect(box.onFiles).toHaveBeenCalledTimes(1);
    expect(page.onFiles).toHaveBeenCalledTimes(1);
  });

  it('a drop a nearer listener already handled is not handled again', () => {
    const { composer, textarea } = layout();
    const box = zone(composer);
    textarea.addEventListener('drop', (e) => e.preventDefault());
    drag('drop', textarea, { files: [file()] });
    expect(box.onFiles).not.toHaveBeenCalled();
  });

  it('finds zones inside shadow roots through the composed path', () => {
    const { outer } = layout();
    const host = document.createElement('div');
    outer.appendChild(host);
    const root = host.attachShadow({ mode: 'open' });
    const inner = document.createElement('div');
    const leaf = document.createElement('span');
    inner.appendChild(leaf);
    root.appendChild(inner);
    const page = zone(outer);
    const shadowZone = zone(inner);

    drag('drop', leaf, { files: [file()] });
    expect(shadowZone.onFiles).toHaveBeenCalledTimes(1);
    expect(page.onFiles).not.toHaveBeenCalled();
  });

  it('a drop with no files hands nothing over', () => {
    const { composer } = layout();
    const box = zone(composer);
    drag('drop', composer, { files: [] });
    expect(box.onFiles).not.toHaveBeenCalled();
  });

  it('unregistering clears the over state and the zone stops taking drops', () => {
    const { outer, composer } = layout();
    const page = zone(outer);
    const box = zone(composer);

    drag('dragenter', composer);
    box.unregister();
    box.unregister();
    expect(box.over).toEqual([true, false]);

    drag('dragover', composer);
    expect(page.isOver()).toBe(true);
    drag('drop', composer, { files: [file()] });
    expect(box.onFiles).not.toHaveBeenCalled();
    expect(page.onFiles).toHaveBeenCalledTimes(1);
  });

  it('stops listening once the last zone is gone, so a drop outside is left to the page', () => {
    const { composer, outside } = layout();
    const box = zone(composer);
    box.unregister();
    const { event } = drag('dragover', outside);
    expect(event.defaultPrevented).toBe(false);
  });

  it('a drag whose dragover stops arriving is taken to have ended', () => {
    vi.useFakeTimers();
    const { composer } = layout();
    const box = zone(composer);
    drag('dragenter', composer);
    vi.advanceTimersByTime(FILE_DRAG_IDLE_MS - 1);
    expect(box.isOver()).toBe(true);
    drag('dragover', composer);
    vi.advanceTimersByTime(FILE_DRAG_IDLE_MS - 1);
    expect(box.isOver()).toBe(true);
    vi.advanceTimersByTime(1);
    expect(box.isOver()).toBe(false);
  });

  it('of two zones on the same element, the later one owns it', () => {
    const { composer } = layout();
    const first = zone(composer);
    const second = zone(composer);
    drag('drop', composer, { files: [file()] });
    expect(second.onFiles).toHaveBeenCalledTimes(1);
    expect(first.onFiles).not.toHaveBeenCalled();
  });
});

describe('useFileDropZone', () => {
  it('follows the element ref, exposes isOver, and unregisters with its scope', async () => {
    const { outer, composer } = layout();
    const target = ref<Element | null>(null);
    const onFiles = vi.fn();
    const onOverChange = vi.fn();
    const scope = effectScope();
    const result = scope.run(() => useFileDropZone(target, { onFiles, onOverChange }))!;
    const page = zone(outer);

    drag('dragover', composer);
    expect(result.isOver.value).toBe(false);
    expect(page.isOver()).toBe(true);

    target.value = composer;
    await nextTick();
    drag('dragover', composer);
    expect(result.isOver.value).toBe(true);
    expect(onOverChange).toHaveBeenLastCalledWith(true);
    drag('drop', composer, { files: [file()] });
    expect(onFiles).toHaveBeenCalledTimes(1);
    expect(result.isOver.value).toBe(false);

    scope.stop();
    drag('drop', composer, { files: [file()] });
    expect(onFiles).toHaveBeenCalledTimes(1);
    expect(page.onFiles).toHaveBeenCalledTimes(1);
  });

  it('moves to a new element when the ref changes', async () => {
    const { composer, outside } = layout();
    const target = ref<Element | null>(composer);
    const onFiles = vi.fn();
    const scope = effectScope();
    scope.run(() => useFileDropZone(target, { onFiles }));
    await nextTick();

    target.value = outside;
    await nextTick();
    drag('drop', composer, { files: [file()] });
    expect(onFiles).not.toHaveBeenCalled();
    drag('drop', outside, { files: [file()] });
    expect(onFiles).toHaveBeenCalledTimes(1);
    scope.stop();
  });
});

describe('useComposerAttachments with dropZone', () => {
  it('a composer inside a page drop area attaches a dropped file once, and the page area does not see it', async () => {
    const { outer, composer, textarea } = layout();
    const page = zone(outer);
    const scope = effectScope();
    const c = scope.run(() => useComposerAttachments({ dropZone: composer }))!;
    await nextTick();

    drag('dragenter', textarea);
    expect(c.isDragOver.value).toBe(true);
    expect(page.over).toEqual([]);

    const dropped = file();
    drag('drop', textarea, { files: [dropped] });
    expect(c.files.value).toEqual([dropped]);
    expect(c.isDragOver.value).toBe(false);
    expect(page.onFiles).not.toHaveBeenCalled();
    scope.stop();
  });

  it('with attachments off the composer is skipped and the drop goes to the area around it', async () => {
    const { outer, composer } = layout();
    const page = zone(outer);
    const scope = effectScope();
    const c = scope.run(() => useComposerAttachments({ dropZone: composer, enabled: () => false }))!;
    await nextTick();

    drag('drop', composer, { files: [file()] });
    expect(c.files.value).toEqual([]);
    expect(page.onFiles).toHaveBeenCalledTimes(1);
    scope.stop();
  });

  it('applies the type and size checks to a dropped file', async () => {
    const { composer } = layout();
    const onReject = vi.fn();
    const scope = effectScope();
    const c = scope.run(() => useComposerAttachments({ dropZone: composer, accept: () => 'image/*', onReject }))!;
    await nextTick();

    drag('drop', composer, { files: [file('notes.txt')] });
    expect(c.files.value).toEqual([]);
    expect(onReject).toHaveBeenCalledTimes(1);
    scope.stop();
  });
});
