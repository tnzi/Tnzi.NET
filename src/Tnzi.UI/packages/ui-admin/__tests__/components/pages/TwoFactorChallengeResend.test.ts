import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { reactive, ref } from 'vue'
import {
  DEFAULT_LOGIN_FEATURES,
  LOGIN_CONTEXT_KEY,
  type LoginCallbacks,
  type LoginContext,
  type TwoFactorChallenge,
} from '@tnzi/ui'
import TwoFactorChallengeModule from '../../../src/pages/login/modules/TwoFactorChallenge.vue'

/**
 * A resend the server refuses must say why. The resend throttle answers 429
 * "please wait N seconds"; showing nothing (or a generic failure) makes a user
 * who only has to wait think delivery is broken.
 */
function mountModule(challenge: TwoFactorChallenge, callbacks: Partial<LoginCallbacks> = {}) {
  const features = DEFAULT_LOGIN_FEATURES
  const ctx: Partial<LoginContext> = {
    translate: (key: string, fallback?: string) => fallback ?? key,
    toggleLoginModule: vi.fn(),
    callbacks,
    ui: reactive({ labeled: false, pill: true }),
    features,
    pendingTwoFactor: ref<TwoFactorChallenge | null>(challenge),
    helpers: {
      setTwoFactorRequired: vi.fn(),
      clearTwoFactor: vi.fn(),
      setPendingActionRequired: vi.fn(),
      clearPendingAction: vi.fn(),
      setCaptchaRequired: vi.fn(),
      clearCaptcha: vi.fn(),
    } as unknown as LoginContext['helpers'],
  }
  return mount(TwoFactorChallengeModule, {
    global: {
      provide: { [LOGIN_CONTEXT_KEY as unknown as symbol]: ctx },
      stubs: {
        InputOtp: {
          name: 'InputOtp',
          props: ['value', 'length'],
          emits: ['update:value', 'finish'],
          template: '<input class="otp" :data-length="length" />',
        },
      },
    },
  })
}

const resendButton = (w: ReturnType<typeof mountModule>) =>
  w.findAll('button').find((b) => b.text() === 'Resend')!

describe('TwoFactorChallenge - resend', () => {
  it("shows the server's message when the resend is refused, and does not start the countdown", async () => {
    const resendTwoFactor = vi.fn(async () => {
      throw new Error('Verification code sent too frequently, please wait 42 seconds')
    })
    const w = mountModule({ challengeId: 'c', method: 'sms', methods: ['sms'] }, { resendTwoFactor })
    await flushPromises()

    await resendButton(w).trigger('click')
    await flushPromises()

    expect(resendTwoFactor).toHaveBeenCalledWith({ challengeId: 'c', method: 'sms' })
    expect(w.find('[role="alert"]').text()).toBe('Verification code sent too frequently, please wait 42 seconds')
    // Still "Resend", not a countdown: the user can try again once the wait is over.
    expect(resendButton(w)).toBeTruthy()
  })

  it('a successful resend clears an earlier error and starts the countdown', async () => {
    const resendTwoFactor = vi
      .fn<NonNullable<LoginCallbacks['resendTwoFactor']>>()
      .mockRejectedValueOnce(new Error('Verification code sent too frequently, please wait 3 seconds'))
      .mockResolvedValueOnce({ maskedAddress: '***-***-1234' })
    const w = mountModule({ challengeId: 'c', method: 'sms', methods: ['sms'] }, { resendTwoFactor })
    await flushPromises()

    await resendButton(w).trigger('click')
    await flushPromises()
    expect(w.find('[role="alert"]').exists()).toBe(true)

    await resendButton(w).trigger('click')
    await flushPromises()
    expect(w.find('[role="alert"]').exists()).toBe(false)
    expect(w.findAll('button').some((b) => b.text() === 'Resend')).toBe(false)
  })
})
