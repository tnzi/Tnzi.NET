/**
 * The framework's card words, from the dictionary (`AiLocaleMessages.approvals`) to the shape the
 * card builders of `run-requests.ts` take.
 */
import type { AiLocaleMessages } from '../../i18n/index';
import type { RunRequestCardLabels } from '../../headless/run-requests';
import type { ReceiptLabels } from '../../headless/resolution-receipt';

/** The receipt words from the dictionary. */
export function receiptLabels(words: AiLocaleMessages['approvals']): ReceiptLabels {
  return {
    allowed: words.receiptAllowed,
    denied: words.receiptDenied,
    withDetail: words.receiptWithDetail,
    said: words.receiptSaid,
    timedOut: words.receiptTimedOut,
    cancelled: words.receiptCancelled,
    answered: words.receiptAnswered,
    declined: words.receiptDeclined,
    planApproved: words.receiptPlanApproved,
    planReturned: words.receiptPlanReturned,
    plan: words.receiptPlan,
    onPhone: words.receiptOnPhone,
    onTablet: words.receiptOnTablet,
    onDesktop: words.receiptOnDesktop,
    onDevice: words.receiptOnDevice,
    footer: words.receiptFooter,
  };
}

/** The framework's card words from the dictionary. */
export function runRequestCardLabels(words: AiLocaleMessages['approvals']): RunRequestCardLabels {
  return {
    permission: {
      title: words.permissionTitle,
      allowOnce: words.allowOnce,
      allowAlways: words.allowAlways,
      reject: words.reject,
      denyWithWords: words.denyWithWords,
      denyWordsPlaceholder: words.denyWordsPlaceholder,
      denyWordsSend: words.denyWordsSend,
      cancel: words.cancel,
      reason: words.reason,
      path: words.path,
      file: words.file,
      url: words.url,
      actions: {
        Bash: words.actionBash,
        Write: words.actionWrite,
        Edit: words.actionEdit,
        MultiEdit: words.actionEdit,
        NotebookEdit: words.actionNotebookEdit,
        WebFetch: words.actionWebFetch,
        WebSearch: words.actionWebSearch,
        other: words.actionOther,
      },
    },
    question: { title: words.questionTitle, titleMany: words.questionTitleMany },
    plan: {
      title: words.planTitle,
      approve: words.approve,
      approveAskEdits: words.approveAskEdits,
      approveAcceptEdits: words.approveAcceptEdits,
      reject: words.revise,
      draft: words.planDraft,
    },
  }
}
