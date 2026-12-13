/**
 * What stays in the conversation once a card the agent waited on is resolved: a receipt of what the
 * user allowed or denied, the answers they gave or the plan they approved, where and when. Read from
 * the tool call the request belonged to (`ToolCallInfo.interaction`), which the stored reply keeps, so
 * a reloaded conversation shows the same receipt. `TResolutionReceipt` renders it; every word comes
 * from the caller.
 */
import { CliInteractionKind, type ToolInteractionDetailDto } from '@tnzi/core/services/ai';
import type { ToolCallInfo } from './useChat';
import { permissionDetail } from './run-requests';

/** The words of a receipt. Placeholders: `{tool}`, `{text}`, `{detail}`, `{feedback}`, `{device}`, `{where}`, `{time}`. */
export interface ReceiptLabels {
  allowed: string;
  denied: string;
  /** `{text}` followed by what was allowed or denied (`{detail}`). */
  withDetail: string;
  /** `{text}` followed by what the user told the agent (`{feedback}`). */
  said: string;
  timedOut: string;
  cancelled: string;
  answered: string;
  declined: string;
  planApproved: string;
  planReturned: string;
  plan: string;
  onPhone: string;
  onTablet: string;
  onDesktop: string;
  onDevice: string;
  /** `{where}` and `{time}`. */
  footer: string;
}

export type ReceiptTone = 'allow' | 'deny' | 'muted';

export interface ResolutionReceiptModel {
  /** The call's id (or the request's). */
  key: string;
  kind: 'permission' | 'question' | 'plan';
  tone: ReceiptTone;
  icon: string;
  /** The one line: what was decided. */
  text: string;
  /** A question's questions with the answers given, in the order asked. */
  answers: { question: string; header: string | null; answer: string }[];
  /** A plan's text (markdown), shown folded. */
  plan: string | null;
  /** Where and when it was answered; null when neither is known. */
  footer: string | null;
}

const RESOLVED = new Set(['Allowed', 'Denied', 'TimedOut', 'Cancelled']);
const DETAIL_MAX = 120;

const fill = (template: string, values: Readonly<Record<string, string>>) =>
  template.replace(/\{(\w+)\}/g, (match, key: string) => (key in values ? values[key]! : match));

/** Whether a call's request has an outcome, so it is shown as a receipt instead of its own card. */
export function isResolvedInteraction(call: Pick<ToolCallInfo, 'interaction'>): boolean {
  return !!call.interaction && RESOLVED.has(call.interaction.status);
}

/** Where it was answered, in the page's words: phone, tablet and desktop by name, anything else as given. */
export function resolvedOnText(resolvedOn: string | null | undefined, labels: ReceiptLabels): string | null {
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

function clockTime(iso: string | null | undefined, locale?: string): string | null {
  if (!iso) return null;
  const time = new Date(iso);
  if (Number.isNaN(time.getTime())) return null;
  return time.toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit' });
}

function footerOf(interaction: ToolInteractionDetailDto, labels: ReceiptLabels, locale?: string): string | null {
  const where = resolvedOnText(interaction.resolvedOn, labels);
  const time = clockTime(interaction.resolvedAt, locale);
  if (where && time) return fill(labels.footer, { where, time });
  return where ?? time;
}

/** One line of what was at stake: the command, the file, the address or the query. */
function permissionLine(call: ToolCallInfo): string | null {
  const input = call.input && typeof call.input === 'object' ? (call.input as Record<string, unknown>) : null;
  const path = input && (typeof input.file_path === 'string' ? input.file_path : typeof input.url === 'string' ? input.url : null);
  const detail = path || permissionDetail({ input: input as Record<string, unknown> | null })?.text || '';
  const line = detail.replace(/\s+/g, ' ').trim();
  if (!line) return null;
  return line.length > DETAIL_MAX ? `${line.slice(0, DETAIL_MAX - 1)}…` : line;
}

function closedText(status: string, labels: ReceiptLabels): string | null {
  if (status === 'TimedOut') return labels.timedOut;
  if (status === 'Cancelled') return labels.cancelled;
  return null;
}

function withFeedback(text: string, feedback: string | null | undefined, labels: ReceiptLabels): string {
  const said = feedback?.trim();
  return said ? fill(labels.said, { text, feedback: said }) : text;
}

/** A call's receipt; null while its request waits, or when it waited on nothing. */
export function receiptOf(call: ToolCallInfo, labels: ReceiptLabels, locale?: string): ResolutionReceiptModel | null {
  const interaction = call.interaction;
  if (!interaction || !isResolvedInteraction(call)) return null;
  const key = call.id ?? interaction.requestId ?? call.name;
  const footer = footerOf(interaction, labels, locale);
  const closed = closedText(interaction.status, labels);
  const allowed = interaction.status === 'Allowed';
  const tone: ReceiptTone = closed ? 'muted' : allowed ? 'allow' : 'deny';

  if (interaction.kind === CliInteractionKind.Question) {
    const given = interaction.answers ?? {};
    const answers = allowed
      ? (interaction.questions ?? Object.keys(given).map((question) => ({ question, header: null })))
          .map((q) => ({ question: q.question, header: q.header ?? null, answer: (given[q.question] ?? []).join(', ') }))
      : [];
    const text = closed ?? (allowed ? labels.answered : withFeedback(labels.declined, interaction.feedback, labels));
    return { key, kind: 'question', tone, icon: 'lucide:message-circle-question', text, answers, plan: null, footer };
  }

  if (interaction.kind === CliInteractionKind.Plan) {
    const text = closed ?? (allowed ? labels.planApproved : withFeedback(labels.planReturned, interaction.feedback, labels));
    const plan = interaction.plan?.trim() ? interaction.plan : null;
    return { key, kind: 'plan', tone, icon: 'lucide:list-checks', text, answers: [], plan, footer };
  }

  const tool = call.name || '?';
  let text = closed;
  if (!text) {
    const base = fill(allowed ? labels.allowed : labels.denied, { tool });
    const detail = permissionLine(call);
    const line = detail ? fill(labels.withDetail, { text: base, detail }) : base;
    text = allowed ? line : withFeedback(line, interaction.feedback, labels);
  }
  return {
    key,
    kind: 'permission',
    tone,
    icon: closed ? 'lucide:circle-slash' : allowed ? 'lucide:shield-check' : 'lucide:shield-x',
    text,
    answers: [],
    plan: null,
    footer,
  };
}
