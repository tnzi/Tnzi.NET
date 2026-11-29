import { describe, it, expect, vi } from 'vitest'
import { isBlank } from '../src/headless/blank'
import { useLoginForm } from '../src/headless/useLoginForm'
import { useRegisterForm } from '../src/headless/useRegisterForm'
import { usePasswordReset } from '../src/headless/usePasswordReset'

/**
 * A whitespace-only value is as empty as a blank one. The backend's [Required]
 * refuses it, so a form that counts it as filled only trades the field message
 * for a failed request. Values with real text in them are submitted untrimmed.
 */

const BLANK = ' \t '

describe('isBlank', () => {
  it.each(['', ' ', '\t\n ', null, undefined])('counts %j as blank', (value) => {
    expect(isBlank(value)).toBe(true)
  })

  it.each(['a', ' a ', '0'])('counts %j as filled', (value) => {
    expect(isBlank(value)).toBe(false)
  })
})

describe('auth composables: whitespace-only fields are empty', () => {
  it('useLoginForm', async () => {
    const onSubmit = vi.fn(async () => undefined)
    const { fields, isValid, validate, errors, submit } = useLoginForm({ showCaptcha: true, onSubmit })
    fields.username.value = BLANK
    fields.password.value = BLANK
    fields.captchaCode.value = BLANK
    expect(isValid.value).toBe(false)
    expect(validate()).toBe(false)
    expect(Object.keys(errors.value).sort()).toEqual(['captchaCode', 'password', 'username'])
    await submit()
    expect(onSubmit).not.toHaveBeenCalled()

    fields.username.value = ' alice '
    fields.password.value = ' secret '
    fields.captchaCode.value = '1234'
    expect(isValid.value).toBe(true)
    await submit()
    expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({ userName: ' alice ', password: ' secret ' }))
  })

  it('useRegisterForm', () => {
    const { fields, canSubmit, validate, errors } = useRegisterForm({ showUsername: true, showPhone: true })
    fields.email.value = BLANK
    fields.userName.value = BLANK
    fields.phoneNumber.value = BLANK
    fields.password.value = BLANK
    fields.confirmPassword.value = BLANK
    expect(canSubmit.value).toBe(false)
    expect(validate()).toBe(false)
    expect(Object.keys(errors.value).sort()).toEqual(['confirmPassword', 'email', 'password', 'phoneNumber', 'userName'])

    fields.email.value = 'a@b.co'
    fields.userName.value = 'alice'
    fields.phoneNumber.value = '5551234'
    fields.password.value = 'secret1'
    fields.confirmPassword.value = 'secret1'
    expect(canSubmit.value).toBe(true)
    expect(validate()).toBe(true)
  })

  it('usePasswordReset', async () => {
    const onSubmit = vi.fn(async () => undefined)
    const { fields, canSendCode, canSubmit, submit, errors } = usePasswordReset({ onSubmit })
    fields.email.value = BLANK
    fields.code.value = BLANK
    fields.password.value = BLANK
    fields.confirmPassword.value = BLANK
    expect(canSendCode.value).toBe(false)
    expect(canSubmit.value).toBe(false)
    await submit()
    expect(onSubmit).not.toHaveBeenCalled()
    expect(Object.keys(errors.value).sort()).toEqual(['code', 'confirmPassword', 'email', 'password'])

    fields.email.value = 'a@b.co'
    expect(canSendCode.value).toBe(true)
  })
})
