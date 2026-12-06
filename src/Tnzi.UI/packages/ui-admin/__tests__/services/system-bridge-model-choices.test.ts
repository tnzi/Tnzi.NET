import { describe, it, expect, vi } from 'vitest'
import { createSystemBridge } from '../../src/services/bridges/system-bridge'

function bridgeWith(getForSetting: ReturnType<typeof vi.fn>) {
  return createSystemBridge({
    settingApi: {} as never,
    accessLogApi: {} as never,
    settingsCenterApi: {} as never,
    modelChoiceApi: { getForSetting } as never,
  })
}

describe('system bridge: model choices', () => {
  it('reads the candidates of a model setting by its key', async () => {
    const data = { models: [{ id: 'a', efforts: ['low'] }], defaultModelId: 'a' }
    const getForSetting = vi.fn(async () => ({ success: true, code: 200, data }))

    await expect(bridgeWith(getForSetting).settingsCenter.getModelChoices('AI:Utility:Model')).resolves.toEqual(data)
    expect(getForSetting).toHaveBeenCalledWith('AI:Utility:Model')
  })

  it('throws on a failure envelope, so the field keeps its text box', async () => {
    const getForSetting = vi.fn(async () => ({ success: false, code: 403, message: 'forbidden' }))

    await expect(bridgeWith(getForSetting).settingsCenter.getModelChoices('AI:Utility:Model')).rejects.toThrow()
  })
})
