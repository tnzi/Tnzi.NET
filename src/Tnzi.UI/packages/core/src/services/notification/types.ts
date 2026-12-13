/**
 * Notification Module Types - Message and notification management
 * Aligned with Tnzi.NET backend Notification module
 */

import type { PagedQueryDto } from '../../types/pagination';
import {
  NotificationType,
  NotificationStatus,
  NotificationPriority,
  TrendInterval,
} from './metadata';

export {
  NotificationType,
  NotificationStatus,
  NotificationPriority,
  TrendInterval,
};

// ============================================
// Admin - Notification Types
// ============================================

/**
 * Recipient input (for creating notifications)
 * Backend: RecipientInput
 */
export interface RecipientInput {
  address: string;
  name?: string | null;
  userId?: string | null;
}

/**
 * Recipient output (for querying notifications)
 * Backend: RecipientOutput
 */
export interface RecipientOutput {
  id: string;
  address: string;
  name?: string | null;
  status: NotificationStatus;
  sentTime?: string | null;
  /**
   * Quiet-hours deferral: delivery was held until this instant instead of being
   * dropped. The value survives delivery, so it must be read together with
   * `status` - a `Sent` row that carries one was delayed, not late.
   */
  deferredUntil?: string | null;
  failureReason?: string | null;
  externalMessageId?: string | null;
  userId?: string | null;
  isRead: boolean;
  readTime?: string | null;
}

/**
 * File info for attachments
 * Backend: Tnzi.Storage.FileInfoDto
 *
 * An attachment must carry either `fileId` (a stored file, materialised by
 * the server through Tnzi.Storage) or `filePath` (a path under
 * `Notification:Attachments:AllowedLocalRoots`, or an allowed URL). One with
 * neither is rejected with 400 at creation; the request is not persisted.
 * Field names mirror the backend serialisation (`filePath` / `fileSize`).
 */
export interface FileInfoDto {
  fileId?: string | null;
  fileName: string;
  filePath?: string | null;
  fileSize?: number;
  contentType?: string | null;
}

/**
 * Notification info (query result)
 * Backend: NotificationInfo
 */
export interface NotificationInfo {
  id: string;
  type: NotificationType;
  subject: string;
  content: string;
  isHtml: boolean;
  status: NotificationStatus;
  sentTime?: string | null;
  failureReason?: string | null;
  retryCount: number;
  maxRetryCount: number;
  totalRecipientCount: number;
  successCount: number;
  failureCount: number;
  creationTime: string;
  priority: NotificationPriority;
  senderId?: string | null;
  category: string;
  templateName?: string | null;
  /** Provider key the message is delivered through; `null` = the channel's default sender. */
  providerKey?: string | null;
  /**
   * Earliest send time (UTC). On a `Scheduled` message it is the scheduled
   * time; on a `Pending` message it is when the message was queued or when its
   * next retry is due; `null` on a `Pending` message means a draft that was
   * created without being sent.
   */
  scheduledTime?: string | null;
  /** Transactional message: exempt from the opt-out list. */
  isTransactional: boolean;
  /**
   * Populated by the detail endpoint only. Rows of the message list and the
   * scheduled list always carry an empty array: read `successCount` /
   * `totalRecipientCount` there, and the delivery report for who and why.
   */
  recipients: RecipientOutput[];
  /** Same as `recipients`: empty on list rows. */
  attachments: FileInfoDto[];
}

/**
 * Create notification request
 * Backend: CreateNotificationRequest
 */
export interface CreateNotificationRequest {
  type: NotificationType;
  subject: string;
  content: string;
  isHtml?: boolean;
  recipients: RecipientInput[];
  attachments?: FileInfoDto[];
  sendImmediately?: boolean;
  maxRetryCount?: number;
  templateName?: string;
  layoutName?: string;
  templateVariables?: Record<string, unknown>;
  category?: string;
  priority?: NotificationPriority;
  senderId?: string;
  scheduledTime?: string;
  /**
   * Transactional message (as opposed to commercial/bulk): exempt from the
   * opt-out list. Defaults to `false`.
   *
   * Set this for password resets, verification codes, invoices and billing
   * notices - the unsubscribe button governs marketing mail, and it must not
   * leave someone unable to receive a login code. When in doubt, leave it
   * unset: the default treats the message as commercial, which errs towards
   * sending one message fewer rather than making an unsubscribe meaningless.
   */
  isTransactional?: boolean;
  /**
   * Provider key: which named sender on the channel delivers this message
   * (a `Notification:MailSenders:{key}` style profile, or a keyed sender
   * registered in code). Leave unset to let the server-side
   * `INotificationProviderSelector` decide; when it does not choose either,
   * the channel's default sender is used. An unregistered key is rejected
   * with 400 at creation - the message is never silently sent through
   * another provider. Keys are case-insensitive.
   */
  providerKey?: string;
}

/**
 * Preview notification request: the rendering inputs, recipients optional.
 * Backend: PreviewNotificationRequest
 *
 * Previewing a template needs no addresses, so unlike
 * {@link CreateNotificationRequest} nothing here is required beyond the
 * channel. Field names match the create request, so a full create request can
 * be previewed as-is (extra fields are ignored). When only `templateName` is
 * given and the template cannot be rendered, the preview fails with the reason
 * instead of falling back to `subject` / `content`.
 */
export interface PreviewNotificationRequest {
  type: NotificationType;
  subject?: string;
  content?: string;
  isHtml?: boolean;
  templateName?: string;
  layoutName?: string;
  templateVariables?: Record<string, unknown>;
  category?: string;
  /** Optional. When given, addresses are validated as on create and counted in `recipientCount`. */
  recipients?: RecipientInput[];
}

/**
 * Query notification request (admin)
 * Backend: QueryNotificationRequest extends PagedQueryDto. Newest first; the
 * endpoint takes no sort parameters.
 */
export interface QueryNotificationRequest extends PagedQueryDto {
  type?: NotificationType;
  status?: NotificationStatus;
  startTime?: string;
  endTime?: string;
  keyword?: string;
  category?: string;
  priority?: NotificationPriority;
  senderId?: string;
}

/**
 * Notification preview result
 * Backend: NotificationPreviewDto
 */
export interface NotificationPreviewDto {
  subject: string;
  content: string;
  isHtml: boolean;
  category: string;
  recipientCount: number;
  templateName?: string | null;
}

/**
 * Delivery report
 * Backend: DeliveryReportDto
 */
export interface DeliveryReportDto {
  messageId: string;
  subject: string;
  type: NotificationType;
  totalRecipients: number;
  sentCount: number;
  failedCount: number;
  pendingCount: number;
  readCount: number;
  successRate: number;
  /**
   * At most 200 rows: failures first, then recipients the framework held
   * back (`Cancelled`), then the rest. The counts above always cover every
   * recipient, so fewer rows than `totalRecipients` means the list is cut.
   */
  recipients: RecipientOutput[];
}

/**
 * What a one-click unsubscribe link would act on.
 * Backend: UnsubscribePreviewDto
 */
export interface UnsubscribePreviewDto {
  /**
   * Masked address (`a***@example.com`). The link may have been forwarded, so
   * the full address is never echoed back - the mask keeps just enough for the
   * recipient to recognise themselves.
   */
  maskedAddress: string;
  channel: NotificationType;
  /** null means the whole channel, not one category of it. */
  category?: string | null;
}

// ============================================
// Admin - Statistics Types
// ============================================

/**
 * Notification statistics
 * Backend: NotificationStatisticsDto
 */
export interface NotificationStatisticsDto {
  totalNotifications: number;
  sentCount: number;
  sendingCount: number;
  failedCount: number;
  pendingCount: number;
  cancelledCount: number;
  successRate: number;
}

/**
 * Channel statistics
 * Backend: ChannelStatisticsDto
 */
export interface ChannelStatisticsDto {
  channel: NotificationType;
  totalCount: number;
  successCount: number;
  failedCount: number;
  successRate: number;
}

/**
 * Status statistics
 * Backend: StatusStatisticsDto
 */
export interface StatusStatisticsDto {
  status: NotificationStatus;
  count: number;
  percentage: number;
}

/**
 * Trend data point
 * Backend: TrendDataPoint
 */
export interface TrendDataPoint {
  label: string;
  startTime: string;
  totalCount: number;
  sentCount: number;
  failedCount: number;
}

/**
 * Notification trend
 * Backend: NotificationTrendDto
 */
export interface NotificationTrendDto {
  interval: TrendInterval;
  startDate: string;
  endDate: string;
  dataPoints: TrendDataPoint[];
}

// ============================================
// User Notification Types (Inbox)
// ============================================

/**
 * User notification inbox item
 * Backend: UserNotificationItem
 */
export interface UserNotificationItem {
  id: string;
  type: NotificationType;
  subject: string;
  category: string;
  priority: NotificationPriority;
  isRead: boolean;
  readTime?: string | null;
  creationTime: string;
}

/**
 * User notification detail (includes content)
 * Backend: UserNotificationDetail extends UserNotificationItem
 */
export interface UserNotificationDetail extends UserNotificationItem {
  content: string;
  isHtml: boolean;
}

/**
 * Query user notification request
 * Backend: QueryUserNotificationRequest extends PagedQueryDto. Newest first; the
 * endpoint takes no sort parameters.
 */
export interface QueryUserNotificationRequest extends PagedQueryDto {
  type?: NotificationType;
  isRead?: boolean;
  category?: string;
  priority?: NotificationPriority;
}

/**
 * Unread count
 * Backend: UnreadCountDto
 */
export interface UnreadCountDto {
  totalUnread: number;
  unreadByCategory: Record<string, number>;
}

// ─── Notification Preference (aka Subscription) ──────────────────────────────

/**
 * User notification preference read DTO. Backend: NotificationPreferenceDto.
 * The Preference entity IS the subscription model in Tnzi.Notification -
 * it controls per-channel+category opt-in and carries quiet-hours / rate-limit.
 */
export interface NotificationPreferenceDto {
  id: string;
  userId: string;
  /** Channel name: Email, Sms, InApp, Webhook */
  channel: string;
  /** Notification category; null = global preference for the channel */
  category?: string;
  isEnabled: boolean;
  /** Quiet hours start, a wall-clock time in `quietHoursTimeZone` ("HH:mm:ss") */
  quietHoursStart?: string;
  /** Quiet hours end (exclusive), a wall-clock time in `quietHoursTimeZone` ("HH:mm:ss") */
  quietHoursEnd?: string;
  /**
   * IANA time zone the quiet hours are read in (e.g. "America/Toronto").
   * null = the two times are UTC. The server evaluates the window in this
   * zone, so it stays at the same local time across daylight-saving changes.
   */
  quietHoursTimeZone?: string | null;
  maxFrequencyPerHour?: number;
}

/**
 * Paged query DTO for GET /admin/notification-preferences.
 * Supports optional filters on user / channel / category / enabled state.
 */
export interface NotificationPreferenceQueryDto {
  pageIndex?: number;
  pageSize?: number;
  orderBy?: string;
  userId?: string;
  channel?: string;
  category?: string;
  isEnabled?: boolean;
}

/**
 * Upsert input DTO, keyed by (channel, category). Used by both
 * PUT /admin/notification-preferences/user/{userId} and the self-service
 * PUT /notification/preferences. Backend: SetNotificationPreferenceDto.
 */
export interface SetNotificationPreferenceDto {
  channel: string;
  category?: string;
  isEnabled: boolean;
  /** "HH:mm:ss"; set both quiet-hours times or neither (else 400) */
  quietHoursStart?: string;
  quietHoursEnd?: string;
  /**
   * IANA time zone id for the quiet hours, in its canonical spelling
   * ("America/Toronto", which is what `Intl` reports). Empty/null = UTC.
   * Stored as given: a non-canonical spelling ("america/toronto"), a Windows
   * name ("Eastern Standard Time") or an id this server cannot resolve is
   * rejected with 400 and errorCode `NOTIFICATION_INVALID_TIME_ZONE`.
   * Start equal to end (a window that never applies) is rejected with 400 too.
   */
  quietHoursTimeZone?: string | null;
  maxFrequencyPerHour?: number;
}

// ─── Opt-outs (address-keyed suppression list) ──────────────────────────────

/**
 * One opt-out row as the admin surface reads it. Backend: OptOutDto.
 *
 * Keyed by ADDRESS, not user: a bulk recipient is often not a user of this
 * system at all. `category: null` means the whole channel. The address is
 * shown in full here (the operator answers "when did this address opt out"
 * with it); only the recipient-facing landing page masks it.
 */
export interface OptOutDto {
  id: string;
  /** Normalised address (trimmed + lower-cased; fax numbers are digits only) */
  address: string;
  channel: NotificationType;
  /** Notification category; null/undefined = every category on that channel */
  category?: string | null;
  /** "one-click link" / "one-click header" / "admin:{userId}" / consumer-defined */
  source?: string | null;
  reason?: string | null;
  creationTime: string;
}

/**
 * Paged query for GET /admin/notification-opt-outs. Backend: OptOutQueryDto.
 */
export interface OptOutQueryDto {
  pageIndex?: number;
  pageSize?: number;
  orderBy?: string;
  /**
   * Contains-match on the normalised address (case-insensitive). With `channel`
   * set, the value is normalised the way that channel's registrations are, so
   * a fax number matches however it is written.
   */
  address?: string;
  channel?: NotificationType;
  /** Exact match; leave empty to see every category */
  category?: string;
  /**
   * With `category` set, also list the channel-wide opt-outs (`category` null)
   * on the same channel. A whole-channel opt-out suppresses every category, so
   * a screen that shows one category cannot explain "why does this person not
   * receive" without those rows. No effect without `category`; pair it with
   * `channel`, otherwise the channel-wide rows of every channel come along.
   */
  includeChannelWide?: boolean;
  /** Opt-out time lower bound (inclusive), ISO 8601 */
  from?: string;
  /** Opt-out time upper bound (inclusive), ISO 8601 */
  to?: string;
}

/**
 * Input for POST /admin/notification-opt-outs (hand-registered opt-out:
 * provider complaint, phone call, imported blocklist). Backend: CreateOptOutDto.
 * Idempotent: an existing (address, channel, category) row is returned as is.
 */
export interface CreateOptOutDto {
  address: string;
  channel: NotificationType;
  /** Leave empty to opt the address out of the whole channel */
  category?: string | null;
  reason?: string | null;
}

/**
 * Platform a registered push device runs on.
 *
 * Does NOT pick a delivery route: all three go out through FCM (iOS via FCM's
 * APNs relay). It is for recognising and counting devices only.
 * Backend: DevicePlatform (Tnzi.Notification.Push).
 *
 * The values are the member names because that is what the server writes on
 * every response (`"Android"`, not `1`). A numeric mirror made
 * `device.platform === DevicePlatform.Ios` false for every row.
 */
export enum DevicePlatform {
  Android = 'Android',
  Ios = 'Ios',
  Web = 'Web',
}

/**
 * Input for POST /notifications/devices.
 *
 * Upsert semantics - call it on every app start. FCM re-issues the token on
 * reinstall, data clear and rotation, and the client cannot know whether the
 * server has seen the current one.
 */
export interface RegisterPushDeviceDto {
  token: string;
  platform: DevicePlatform;
  deviceName?: string;
  /**
   * Platform-reported device identifier (iOS `identifierForVendor`, a Firebase
   * installation id, Android SSAID...). Optional.
   *
   * ★ For RECOGNITION ONLY - it addresses nothing. It is a value the client
   * asserts and the server cannot verify, and it travels through business
   * tables, logs and the admin UI. Addressing by it would make hijacking a
   * device's push address a single ordinary request. Delivery is addressed by
   * `userId` or by the device key alone.
   */
  externalDeviceId?: string;
}

/**
 * Input for POST /notifications/devices/unregister (sign-out).
 *
 * The token travels in the body, not the query string: a query string is
 * copied verbatim into access logs and reverse-proxy logs, and this value IS
 * the "which device has this app installed" fact.
 */
export interface UnregisterPushDeviceDto {
  token: string;
}

/**
 * A registered push device.
 *
 * `tokenMask` is a masked tail (e.g. `…a1b2c3d4`), never the full token: the
 * list, not the token, is the sensitive part - one query would otherwise export
 * "who has this app installed on which devices". Unregister by `id`.
 */
export interface PushDeviceDto {
  id: string;
  /**
   * The user signed in on this device, or `undefined` for an anonymous device.
   *
   * A row carries two addressing dimensions that can coexist: the signed-in
   * user, and the device's own anonymous identity. An app with no accounts at
   * all only ever produces rows without a `userId`.
   */
  userId?: string;
  tokenMask: string;
  platform: DevicePlatform;
  deviceName?: string;
  /** Platform-reported identifier, for recognition only - it addresses nothing. */
  externalDeviceId?: string;
  lastSeenAt: string;
  creationTime: string;
  /**
   * End of this registration's lease. Past it the device receives nothing until
   * it registers or renews again, and a while later it is deleted.
   */
  expiresAt: string;
  isExpired: boolean;
}

/** Input for POST /notifications/devices/renew: extends this device's lease. */
export interface RenewPushDeviceDto {
  token: string;
}

/**
 * What the server hands back when an anonymous device registers.
 *
 * ★ `deviceKey` is plaintext exactly once and is never retrievable again - only
 * its hash is stored. Persist it in the platform's secure storage (iOS Keychain
 * / Android Keystore) right away: losing it loses this device's identity, and
 * there is deliberately no recovery endpoint, because such an endpoint would be
 * a bypass around the key itself.
 *
 * ★ `deviceId` is public and `deviceKey` is private, and they do different jobs.
 * The id goes into business records as the ownership key ("which device
 * submitted this form") and travels through the server, the admin UI and logs;
 * the key only ever proves "I am that device". Knowing the id does not let
 * anyone re-point the row, which is the whole reason they are separate values.
 */
export interface AnonymousDeviceRegistrationDto {
  /** Always present. The client does not need to store it - every call returns it. */
  deviceId: string;
  /**
   * Present ONLY on the call that issued it; absent when you passed a key in.
   *
   * ★ That is what lets registration and refresh be the same call: pass the key
   * if you have one, store the key if one comes back. The client never has to
   * decide whether this is a first launch.
   */
  deviceKey?: string;
  /** End of this registration's lease; register or renew before it passes. */
  expiresAt: string;
}

/**
 * Input for POST /notifications/push/read. Tags are the stable notification ids
 * pushes were sent with (at most 64 characters of `A-Z a-z 0-9 . _ : -`).
 */
export interface MarkPushReadDto {
  tags: string[];
}

/** What marking tags as read did. */
export interface PushReadResultDto {
  /** Delivery records newly marked as read. */
  marked: number;
  /** Delayed pushes for these tags that will no longer be sent. */
  deferralsCancelled: number;
  /** Devices sent a silent `dismiss` message. */
  dismissalsSent: number;
  /**
   * Devices that cannot receive a silent message (web push): they learn the
   * tags from the next push's data or from the read-tags query.
   */
  awaitingDevice: number;
}

/** Answer of GET /notifications/push/devices/{deviceId}/read-tags. */
export interface PushReadTagsDto {
  /** Tags read but not yet cleared on this device, newest first. */
  tags: string[];
}

/** Paged query for GET /admin/notification-devices. */
export interface PushDeviceQueryDto {
  pageIndex?: number;
  pageSize?: number;
  orderBy?: string;
  userId?: string;
  platform?: DevicePlatform;
  lastSeenAfter?: string;
  /**
   * `true` shows only anonymous devices, `false` only devices with a signed-in
   * user; omit to show both.
   *
   * Without this filter an anonymous device can only be spotted by an empty
   * user column, which on screen is indistinguishable from a page that has not
   * finished loading.
   */
  anonymousOnly?: boolean;
  /**
   * Exact match on the platform-reported device identifier.
   *
   * For the case where an operator only has the identifier a user read out to
   * them: the token comes back masked and the client never sees the row id.
   * This is a lookup filter, not an addressing path.
   */
  externalDeviceId?: string;
}
