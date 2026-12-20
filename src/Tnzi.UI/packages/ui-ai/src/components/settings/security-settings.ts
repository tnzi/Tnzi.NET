/**
 * The parts `TSecuritySettings` can render. A settings page that splits the
 * account into segments shows each part where it belongs (two-factor beside
 * the profile and password, the sessions on a page of their own); each part
 * loads only what it shows.
 */
export type SecuritySettingsPart = 'twoFactor' | 'sessions';

/** Both parts, two-factor first: what `TSecuritySettings` renders by default. */
export const SECURITY_SETTINGS_PARTS: readonly SecuritySettingsPart[] = Object.freeze(['twoFactor', 'sessions']);
