/**
 * `@tnzi/ui-ai`'s back layers, started before the router is created (as `defineChatApp` does), so
 * `history-layers-page.ts` runs the shell with the module that also writes the browser history.
 * On a narrow screen its model of the history starts with the first layer an app creates (a
 * drawer or a dialog that back closes); one is created here and never opened. From then on it
 * steps back and pushes the current entry again after each back (clearing forward history), and
 * on iOS it pushes the first entry twice.
 */
import { createBackLayer, installBackLayers } from '../../../../ui-ai/dist/headless/back-layers.js'

installBackLayers()
createBackLayer(() => undefined)
