/**
 * An approval card as one row of a list (an overview's "needs you" list): the card's title and one
 * line of what is at stake, its answers (`approvalRowChoices`), or the way it ended once answered
 * elsewhere. `TApprovalRow` renders it; the
 * card model is the same `ApprovalCardModel` the full card (`TApprovalCard`) takes.
 */
import type { ApprovalCardModel, ApprovalChoice } from './approval-card';
import type { ApprovalResolution } from './approval-queue';

/** A card's answers split for a row: the ones in the row, the rest on a line under it. */
export interface ApprovalRowChoices {
  /** The answers at the row's end, in the card's order. */
  row: ApprovalChoice[];
  /** Every other answer, in the card's order. */
  below: ApprovalChoice[];
  /**
   * No answer is the card's recommended one (`primary`): every answer has the same weight, wherever
   * it goes. The row then draws them all alike, as the full card does.
   */
  peers: boolean;
}

/** The most answers of equal weight a row holds at its end; with more, they all go on the line under it. */
export const APPROVAL_ROW_PEER_MAX = 3;

/**
 * Splits a card's answers for a row, both parts in the card's order.
 *
 * With a recommended answer (`primary`): it and the card's first refusal sit at the row's end, any
 * other answer goes under the row, in a quieter style.
 *
 * Without one, the answers are peers: up to `APPROVAL_ROW_PEER_MAX` of them sit at the row's end,
 * more all go under it together. None of them is set apart from the others, so a row never suggests
 * an answer the card did not recommend.
 */
export function approvalRowChoices(choices: readonly ApprovalChoice[]): ApprovalRowChoices {
  const main = choices.find((c) => c.primary);
  if (!main) {
    const fits = choices.length <= APPROVAL_ROW_PEER_MAX;
    return { row: fits ? [...choices] : [], below: fits ? [] : [...choices], peers: true };
  }
  const deny = choices.find((c) => c.tone === 'deny' && c !== main);
  const inRow = new Set([main, deny].filter((c): c is ApprovalChoice => !!c));
  return {
    row: choices.filter((c) => inRow.has(c)),
    below: choices.filter((c) => !inRow.has(c)),
    peers: false,
  };
}

/** The row's one line under the title: the card's summary, else the first line of its text, else its first field. */
export function approvalRowDetail(card: Pick<ApprovalCardModel, 'summary' | 'detail' | 'fields'>): string | null {
  const summary = card.summary?.trim();
  if (summary) return summary;
  const text = card.detail?.text.split('\n').find((line) => line.trim())?.trim();
  if (text) return text;
  const field = card.fields[0];
  return field ? `${field.label}: ${field.value}` : null;
}

/** The words of a row that ended elsewhere. `{where}` is one of the `on*` words. */
export interface ApprovalRowLabels {
  approved: string;
  /** `{where}`. */
  approvedWhere: string;
  declined: string;
  /** `{where}`. */
  declinedWhere: string;
  expired: string;
  cancelled: string;
  onPhone: string;
  onTablet: string;
  onDesktop: string;
  /** `{device}` = the device or client as the answer named it. */
  onDevice: string;
}

const fill = (template: string, values: Readonly<Record<string, string>>) =>
  template.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? values[key]! : match));

/** Where it was answered, in the row's words: phone, tablet and desktop by name, anything else as given. */
function whereText(resolvedOn: string | null | undefined, labels: ApprovalRowLabels): string | null {
  const device = resolvedOn?.trim();
  if (!device) return null;
  switch (device.toLowerCase()) {
    case 'phone':
    case 'mobile':
      return labels.onPhone;
    case 'tablet':
      return labels.onTablet;
    case 'desktop':
    case 'computer':
    case 'web':
      return labels.onDesktop;
    default:
      return fill(labels.onDevice, { device });
  }
}

export type ApprovalRowTone = 'allow' | 'deny' | 'muted';

/** How a row that ended elsewhere reads: a short state ("Approved on your phone") and its tone. */
export function approvalRowState(resolution: ApprovalResolution, labels: ApprovalRowLabels): { text: string; tone: ApprovalRowTone } {
  if (resolution.status === 'expired') return { text: labels.expired, tone: 'muted' };
  if (resolution.status === 'cancelled') return { text: labels.cancelled, tone: 'muted' };
  const approved = resolution.status === 'approved';
  const where = whereText(resolution.resolvedOn, labels);
  const text = where
    ? fill(approved ? labels.approvedWhere : labels.declinedWhere, { where })
    : approved ? labels.approved : labels.declined;
  return { text, tone: approved ? 'allow' : 'deny' };
}
