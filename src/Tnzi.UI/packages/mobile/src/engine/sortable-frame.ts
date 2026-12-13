/**
 * The engine's sortable lists measure the drag against the page around the
 * list: on the first move they read the offset and height of the nearest
 * `.page` and the scroll position of the nearest `.page-content`. A sheet is
 * moved to the shell root when it opens, outside every page, so a sortable
 * list in a sheet found neither and threw on the first move.
 *
 * `lendPageFrameToSorting(body)` gives the sheet's body those two classes
 * from the moment a drag handle inside it is pressed until the drag ends, so
 * the engine measures against the sheet's body (the visible, scrolling part
 * of the sheet). The engine's sheet ignores touches that start on a drag
 * handle, so the classes do not change how the sheet itself moves. Rules in
 * `components.css` keep the borrowed page class from changing the body's
 * layout.
 */

const PAGE_CLASS = 'page';
const SCROLL_AREA_CLASS = 'page-content';
const HANDLE_SELECTOR = '.sortable-handler';

export function lendPageFrameToSorting(body: HTMLElement): () => void {
  let lent: string[] = [];

  function release(): void {
    // After the engine's own end handler (bubbling, on the document) ran.
    setTimeout(() => {
      for (const cls of lent) body.classList.remove(cls);
      lent = [];
    }, 0);
  }

  function onStart(event: Event): void {
    const target = event.target as Element | null;
    if (!target?.closest?.(HANDLE_SELECTOR)) return;
    lent = [PAGE_CLASS, SCROLL_AREA_CLASS].filter((cls) => !body.classList.contains(cls));
    for (const cls of lent) body.classList.add(cls);
    const end = (): void => {
      document.removeEventListener('touchend', end, true);
      document.removeEventListener('touchcancel', end, true);
      document.removeEventListener('mouseup', end, true);
      release();
    };
    document.addEventListener('touchend', end, true);
    document.addEventListener('touchcancel', end, true);
    document.addEventListener('mouseup', end, true);
  }

  body.addEventListener('touchstart', onStart, true);
  body.addEventListener('mousedown', onStart, true);
  return () => {
    body.removeEventListener('touchstart', onStart, true);
    body.removeEventListener('mousedown', onStart, true);
    for (const cls of lent) body.classList.remove(cls);
    lent = [];
  };
}
