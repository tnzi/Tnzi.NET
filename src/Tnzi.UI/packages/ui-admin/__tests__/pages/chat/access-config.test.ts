import { describe, it, expect } from 'vitest'
import type { ChatRoleAccessDto } from '@tnzi/core/services/chat'
import { isShownInChat, nextDisplayRoles, parseRoleNames } from '../../../src/pages/chat/access-config'

const role = (name: string, isSuperAdmin = false): ChatRoleAccessDto =>
  ({ roleId: name, name, memberCount: 0, canUse: false, isSuperAdmin })

const sales = role('Sales')
const finance = role('Finance')
const hr = role('HR')
const admin = role('Admin', true)
const roles = [admin, finance, hr, sales]

describe('chat access config', () => {
  it('parses role names the way the server does', () => {
    expect([...parseRoleNames(' Sales ;finance\nHR,,')]).toEqual(['sales', 'finance', 'hr'])
    expect(parseRoleNames(null).size).toBe(0)
    expect(parseRoleNames('  ').size).toBe(0)
  })

  it('an empty list shows every role except super admin roles', () => {
    expect(isShownInChat(sales, new Set())).toBe(true)
    expect(isShownInChat(admin, new Set())).toBe(false)
    expect(isShownInChat(admin, new Set(['admin']))).toBe(false)
    expect(isShownInChat(hr, new Set(['sales']))).toBe(false)
  })

  it('turning one role off from "all" writes the others', () => {
    expect(nextDisplayRoles(roles, new Set(), hr, false)).toBe('Finance, Sales')
  })

  it('turning the last missing role back on returns to "all" (null)', () => {
    expect(nextDisplayRoles(roles, new Set(['finance', 'sales']), hr, true)).toBeNull()
  })

  it('turning the last shown role off says "none" with an empty string', () => {
    expect(nextDisplayRoles(roles, new Set(['sales']), sales, false)).toBe('')
  })

  it('drops names of roles that no longer exist', () => {
    expect(nextDisplayRoles(roles, new Set(['sales', 'gone']), finance, true)).toBe('Finance, Sales')
  })
})
