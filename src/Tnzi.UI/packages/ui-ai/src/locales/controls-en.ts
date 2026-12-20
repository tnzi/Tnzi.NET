/**
 * The words of the controls and dialogs (`@tnzi/ui-ai/controls`, `@tnzi/ui-ai/dialogs`) in English:
 * the `common` and `imageViewer` sections of the package catalogue, on their own so a page built
 * from those entries can be translated without carrying the whole catalogue
 * (`@tnzi/ui-ai/locales/controls-en`, with `createControlsI18nPlugin`). The full catalogue (`en`)
 * holds these same objects.
 */
export const controlsEn = {
  imageViewer: {
    /** Accessible name of the full-size image viewer when the picture has no name. */
    label: 'Image',
    previous: 'Previous image',
    next: 'Next image',
    /** {index} = the picture shown, {count} = how many there are. */
    counter: '{index} / {count}',
    failed: "This image couldn't be loaded",
    zoomIn: 'Zoom in',
    zoomOut: 'Zoom out',
    /** The button between the two zoom buttons: shows the zoom as {percent}%, a press fits the picture again. */
    fit: 'Fit to screen',
    /** {percent} = the zoom, 100 when the picture fits the screen. */
    zoomLevel: '{percent}%',
  },
  common: {
    /** Read for something going on that has no words of its own (a `TSegmented` option's `running`). */
    running: 'Working',
    loading: 'Loading...',
    error: 'Error',
    cancel: 'Cancel',
    confirm: 'Confirm',
    save: 'Save',
    delete: 'Delete',
    edit: 'Edit',
    close: 'Close',
    search: 'Search',
    noData: 'No data',
    retry: 'Retry',
    refresh: 'Refresh',
    all: 'All',
    user: 'User',
    actions: 'Actions',
    yes: 'Yes',
    no: 'No',
    minimize: 'Minimize',
    maximize: 'Maximize',
    restore: 'Restore',
    resizeColumn: 'Resize column {name}',
    moreInfo: 'More information',
    /** A searchable list (`TSearchSelect`) that found nothing for the words typed. */
    noMatches: 'No matches',
    /** Empties a field (`TSearchSelect`'s clear button). */
    clear: 'Clear',
    /** A list whose options could not be loaded. */
    loadFailed: 'Could not load',
    /** A remove button on a chip or a file; `{name}` is what it removes. */
    removeItem: 'Remove {name}',
    /** The navigation landmark of a breadcrumb. */
    breadcrumb: 'Breadcrumb',
    /** The button that shows the folded middle of a long breadcrumb. */
    showPath: 'Show the whole path',
    /** A file on its way up or down; `{percent}` is how far along. */
    uploading: 'Uploading {percent}%',
    downloading: 'Downloading {percent}%',
    /** A file whose transfer failed. */
    transferFailed: 'Failed',
    /** A tag already in the list; `{value}` is the tag. */
    tagDuplicate: '"{value}" is already in the list',
    /** A tag longer than the list allows. */
    tagTooLong: 'Up to {max} characters each',
    /** A list that holds no more tags. */
    tagTooMany: 'Up to {max} items',
    /** What a carousel is, for screen readers (`aria-roledescription`). */
    carousel: 'Carousel',
    /** What one slide of a carousel is, for screen readers. */
    slide: 'Slide',
    /** Which slide of how many. */
    slideOf: '{index} of {total}',
    previousSlide: 'Previous slide',
    nextSlide: 'Next slide',
    /** A carousel dot. */
    goToSlide: 'Slide {index}',
    /** A number stepper's plus and minus buttons. */
    increase: 'Increase',
    decrease: 'Decrease',
    /** The words of the status vocabulary (`TStatusTag`): waiting its turn, under way, worked, the person must act, did not work, stopped with no verdict. */
    statusPending: 'Waiting',
    statusRunning: 'In progress',
    statusSuccess: 'Done',
    statusAttention: 'Needs you',
    statusFailed: 'Failed',
    statusEnded: 'Ended',
    /** The accessible name of a section page's list of sections (`TSectionPage`). */
    sections: 'Sections',
    /** The navigation landmark of a pager (`TPager`), its buttons, a page button and the rows shown. */
    pagination: 'Pagination',
    previousPage: 'Previous page',
    nextPage: 'Next page',
    pageNumber: 'Page {page}',
    pageRange: '{from}–{to} of {total}',
    /** A drag handle between two panes (`TResizeHandle`) with no name of its own. */
    resizePane: 'Resize',
    /** `TSwatchPicker`'s own-colour entry and its hex field. */
    customColor: 'Custom color',
    hexColor: 'Hex color',
    /** The names of the palette's colours (`--tnzi-ai-palette-*`, `TSwatchPicker`'s default swatches). */
    colorRed: 'Red',
    colorOrange: 'Orange',
    colorYellow: 'Yellow',
    colorGreen: 'Green',
    colorTeal: 'Teal',
    colorBlue: 'Blue',
    colorIndigo: 'Indigo',
    colorPurple: 'Purple',
    colorPink: 'Pink',
    colorBrown: 'Brown',
    colorGrey: 'Gray',
    /** The menu that holds what does not fit (`TSegmented overflow="menu"`) and the arrows of a scrolling row. */
    moreOptions: 'More',
    scrollBack: 'Scroll back',
    scrollForward: 'Scroll forward',
    /** What a screen reader hears before an unread row's title (`TListItem` `unread`). */
    unread: 'Unread',
    /** The back row of a submenu opened in a menu's place (`TMenuSubmenu`); `{label}` is the submenu. */
    backTo: 'Back to {label}',
  },
};

/** The controls' catalogue: the sections of `AiLocaleMessages` the controls and dialogs read. */
export type AiControlsMessages = {
  [K in keyof typeof controlsEn]: { [P in keyof (typeof controlsEn)[K]]: string };
};
