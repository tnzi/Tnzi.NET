// @vitest-environment node
/**
 * A settings row says what it is in its label. A line that only adds to the
 * label (what a passkey is, which language "Language" means here) goes behind
 * the row's info tip (`tip`), not into a description that stays on screen;
 * a description is for what the person has to see to act (an address still
 * missing). A line that only repeats the label is not written at all.
 */
import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { dirname, resolve } from 'node:path'
import { en } from '../../src/locales/en'
import { zhCn } from '../../src/locales/zh-cn'

const src = (path: string) =>
  readFileSync(resolve(dirname(fileURLToPath(import.meta.url)), '../../src', path), 'utf8')

describe('settings rows', () => {
  it.each([
    ['components/settings/TSecuritySettings.vue', 'securitySettings.emailCodeHint'],
    ['components/settings/TSecuritySettings.vue', 'securitySettings.passkeyHint'],
    ['components/settings/TPersonalizationSettings.vue', 'personalizationSettings.languageHint'],
  ])('%s puts %s behind the tip', (file, key) => {
    const source = src(file)
    expect(source).toMatch(new RegExp(`:tip="[^"]*t\\.${key.replace('.', '\\.')}`))
    expect(source).not.toMatch(new RegExp(`:description="[^"]*t\\.${key.replace('.', '\\.')}`))
  })

  it('keeps the missing address in sight on the email row', () => {
    expect(src('components/settings/TSecuritySettings.vue')).toMatch(/:description="[^"]*emailNeedsAddress/)
  })

  it('writes no line under the interface language that repeats its label', () => {
    expect(src('components/chat/TChatApp.vue')).not.toContain('t.settings.languageHint')
    expect('languageHint' in en.settings).toBe(false)
    expect('languageHint' in zhCn.settings).toBe(false)
  })
})
