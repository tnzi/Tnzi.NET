import { describe, it, expect, beforeEach } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { defineComponent, h, nextTick, ref, type ComputedRef } from 'vue'
import { mount } from '@vue/test-utils'
import {
  aggregateUserCenterBadges,
  useUserCenterBadge,
} from '../../src/headless/useUserCenterBadge'
import {
  ADMIN_USER_CENTER_CONFIG_KEY,
  type AdminUserCenterConfig,
} from '../../src/plugin/user-center-config'
import { useAdminAuthStore } from '../../src/stores/useAdminAuthStore'
import { useAdminRouteStore } from '../../src/stores/useAdminRouteStore'
import type { NavBadgeValue } from '../../src/utils/nav-badge'

const Body = { render: () => null }

function badgeFor(config?: AdminUserCenterConfig): ComputedRef<NavBadgeValue> {
  let out!: ComputedRef<NavBadgeValue>
  const Probe = defineComponent({
    setup() {
      out = useUserCenterBadge()
      return () => h('div')
    },
  })
  mount(Probe, { global: config ? { provide: { [ADMIN_USER_CENTER_CONFIG_KEY]: config } } : {} })
  return out
}

function signIn(permissions: string[], roles: string[] = []) {
  useAdminAuthStore().setUserInfo({ id: '1', username: 'u', displayName: 'u', roles, permissions })
}

describe('aggregateUserCenterBadges', () => {
  it('sums positive counts', () => {
    expect(aggregateUserCenterBadges([2, 3, null])).toBe(5)
  })

  it('ignores what the nav would not paint (0 / negative / NaN / blank / nullish)', () => {
    expect(aggregateUserCenterBadges([0, -1, Number.NaN, '  ', null, undefined])).toBeNull()
    expect(aggregateUserCenterBadges([])).toBeNull()
  })

  it('falls back to the first string label when no count is positive', () => {
    expect(aggregateUserCenterBadges([0, ' ', 'NEW', 'HOT'])).toBe('NEW')
  })

  it('a count wins over a string label', () => {
    expect(aggregateUserCenterBadges(['NEW', 1])).toBe(1)
  })
})

describe('useUserCenterBadge', () => {
  beforeEach(() => setActivePinia(createPinia()))

  it('is null with no config, and with sections that carry no badge', () => {
    expect(badgeFor().value).toBeNull()
    expect(badgeFor({ sections: [{ key: 'a', label: 'A', component: Body }] }).value).toBeNull()
  })

  it('follows a ref live', async () => {
    const count = ref(2)
    const badge = badgeFor({ sections: [{ key: 'mail', label: 'Mail', component: Body, badge: count }] })
    expect(badge.value).toBe(2)
    count.value = 0
    await nextTick()
    expect(badge.value).toBeNull()
  })

  it('totals several visible sections', () => {
    const badge = badgeFor({
      sections: [
        { key: 'a', label: 'A', component: Body, badge: 1 },
        { key: 'b', label: 'B', component: Body, badge: () => 4 },
      ],
    })
    expect(badge.value).toBe(5)
  })

  it('a section hidden by permission, role, module or group does not light it', () => {
    signIn(['mail.view'], ['Staff'])
    useAdminRouteStore().setAvailableModules(new Set(['identity']))
    const badge = badgeFor({
      hideGroups: ['Hidden'],
      sections: [
        { key: 'p', label: 'P', component: Body, badge: 1, permission: 'billing.view' },
        { key: 'r', label: 'R', component: Body, badge: 1, roles: ['Partner'] },
        { key: 'm', label: 'M', component: Body, badge: 1, module: 'storage' },
        { key: 'g', label: 'G', component: Body, badge: 1, group: 'Hidden' },
      ],
    })
    expect(badge.value).toBeNull()
  })

  it('a section the person can see does light it', () => {
    signIn(['mail.view'], ['Staff'])
    const badge = badgeFor({
      sections: [{ key: 'mail', label: 'Mail', component: Body, badge: 3, permission: 'mail.view', roles: ['staff'] }],
    })
    expect(badge.value).toBe(3)
  })
})
