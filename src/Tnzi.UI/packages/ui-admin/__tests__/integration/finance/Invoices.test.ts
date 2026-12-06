import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'

/**
 * Invoices page - read-only list + #detail drawer + useDetail line editor.
 */
vi.mock('../../../src/plugin/client', () => ({
  useAdminClient: () => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() }),
}))

// Mutable so a test can arrive with a hand-off in the URL.
const routeQuery = vi.hoisted(() => ({ current: {} as Record<string, string> }))

vi.mock('vue-router', () => ({
  useRoute: () => ({ query: routeQuery.current, params: {}, path: '/admin/finance/invoices', fullPath: '/admin/finance/invoices', hash: '', name: 'finance.invoices', meta: {} }),
  useRouter: () => ({ push: vi.fn(), replace: vi.fn(), back: vi.fn() }),
}))

const fetchList = vi.fn(async () => ({ items: [{ id: 'd1', number: 'INV-000001', status: 'Posted', docDate: '2026-07-01', currency: 'USD', total: 100, appliedTotal: 0 }], totalCount: 1, pageIndex: 1, pageSize: 20 }))

const docSection = {
  fetch: fetchList,
  getById: vi.fn(async () => null),
  createDraft: vi.fn(),
  updateDraft: vi.fn(),
  deleteDraft: vi.fn(),
  post: vi.fn(),
  voidDoc: vi.fn(),
}
const crudSection = {
  fetch: fetchList,
  create: vi.fn(),
  update: vi.fn(),
  delete: vi.fn(),
}
const listOnly = vi.fn(async () => [])

vi.mock('../../../src/services/bridges/finance-bridge', async (importOriginal) => {
  const original = await importOriginal<Record<string, unknown>>()
  return {
    FinanceDocumentStatus: original.FinanceDocumentStatus,
    PaymentDirection: original.PaymentDirection,
    FinancePartyType: original.FinancePartyType,
    SettlementDocType: original.SettlementDocType,
    PAYMENT_METHODS: original.PAYMENT_METHODS,
    ItemType: original.ItemType,
    createFinanceBridge: () => ({
      accounts: { tree: vi.fn(async () => []) },
      customers: crudSection,
      vendors: crudSection,
      items: crudSection,
      taxes: {
        agencies: listOnly, rates: listOnly, codes: listOnly,
        createAgency: vi.fn(), updateAgency: vi.fn(), deleteAgency: vi.fn(),
        createRate: vi.fn(), updateRate: vi.fn(), deleteRate: vi.fn(),
        createCode: vi.fn(), updateCode: vi.fn(), deleteCode: vi.fn(),
      },
      invoices: docSection,
      bills: docSection,
      expenses: docSection,
      creditMemos: docSection,
      payments: docSection,
      settlements: { applications: listOnly, openDocuments: listOnly, apply: vi.fn(), unapply: vi.fn() },
    }),
  }
})

import Page from '../../../src/pages/finance/Invoices.vue'
import { applyDocumentSearch } from './document-search.helper'

const stubs = {
  Card: { name: 'Card', template: '<div><slot /></div>' },
  DataTable: { name: 'DataTable', props: ['data'], template: '<div class="n-data-table-stub" />' },
  Pagination: { name: 'Pagination', template: '<div />' },
  Button: { name: 'Button', template: '<button @click="$emit(\'click\')"><slot /></button>' },
  Drawer: { name: 'Drawer', props: ['show'], template: '<div v-if="show"><slot /></div>' },
  DrawerContent: { name: 'DrawerContent', template: '<div><slot /></div>' },
  Modal: { name: 'Modal', props: ['show'], template: '<div v-if="show"><slot /><slot name="footer" /></div>' },
  Descriptions: { name: 'Descriptions', template: '<div><slot /></div>' },
  DescriptionsItem: { name: 'DescriptionsItem', template: '<div><slot /></div>' },
  Select: { name: 'Select', template: '<select />' },
  Input: { name: 'Input', template: '<input />' },
  InputNumber: { name: 'InputNumber', template: '<input type="number" />' },
  DatePicker: { name: 'DatePicker', template: '<input type="date" />' },
  Tabs: { name: 'Tabs', template: '<div><slot /></div>' },
  TabPane: { name: 'TabPane', template: '<div><slot /></div>' },
}

describe('Finance Invoices page', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    fetchList.mockClear()
    listOnly.mockClear()
    routeQuery.current = {}
  })

  it('mounts and loads its data', async () => {
    mount(Page, { global: { stubs } })
    await flushPromises()
    expect(fetchList.mock.calls.length).toBeGreaterThan(0)
  })
  // The list endpoint binds its filters by name: invoices filter by customer (`customerId`), and a
  // key it does not declare is dropped without an error, so the list would
  // claim to be filtered while showing every party. The date goes out as the
  // picked calendar day; the picker's epoch number fails model binding.
  it('the advanced search filters by the party key the list endpoint binds, and a calendar date', async () => {
    const wrapper = mount(Page, { global: { stubs } })
    await flushPromises()
    const filters = await applyDocumentSearch(wrapper)
    expect(filters).toEqual({ dateFrom: '2026-01-15', customerId: 'party-1' })
  })

  // The customer work surface hands off with `?entry=new&party=<id>`. `new` is
  // useDetail's create token - spelling it `create` silently opens nothing,
  // which typecheck and a push-payload assertion both wave through.
  // A draft update replaces the invoice, rate included: a manual rate the
  // editor does not show must survive an edit made for something else.
  it('saving an edited draft sends back its manual exchange rate', async () => {
    docSection.getById.mockResolvedValueOnce({
      id: 'i9', status: 'Draft', customerId: 'c1', docDate: '2026-07-01', currency: 'EUR', exchangeRate: 1.48, memo: null,
      lines: [{ id: 'l1', lineNumber: 1, itemId: null, description: 'Licence', accountId: 'a1', quantity: 2, unitPrice: 50, amount: 100, taxCodeId: null }],
    } as never)
    docSection.updateDraft.mockClear().mockResolvedValueOnce({ id: 'i9' } as never)
    const wrapper = mount(Page, { global: { stubs } })
    await flushPromises()

    const vm = wrapper.vm as unknown as { openEdit: (row: { id: string }) => void }
    vm.openEdit({ id: 'i9' })
    await flushPromises()
    const editorVm = wrapper.findComponent({ name: 'DocumentEditor' }).vm as unknown as { memo: string; save: (post: boolean) => Promise<void> }
    editorVm.memo = 'PO 4411'
    await editorVm.save(false)

    expect(docSection.updateDraft).toHaveBeenCalledWith('i9', expect.objectContaining({ memo: 'PO 4411', currency: 'EUR', exchangeRate: 1.48 }))
    wrapper.unmount()
  })

  it('saving an edited draft sends back the manual tax amount the editor does not show', async () => {
    docSection.getById.mockResolvedValueOnce({
      id: 'i10', status: 'Draft', customerId: 'c1', docDate: '2026-07-01', currency: 'CAD', exchangeRate: 0, memo: null,
      lines: [{ id: 'l1', lineNumber: 1, itemId: null, description: 'Filing fee', accountId: 'a1', quantity: 1, unitPrice: 20.05, amount: 20.05, taxCodeId: 'hst', taxAmount: 2.6 }],
    } as never)
    docSection.updateDraft.mockClear().mockResolvedValueOnce({ id: 'i10' } as never)
    const wrapper = mount(Page, { global: { stubs } })
    await flushPromises()

    const vm = wrapper.vm as unknown as { openEdit: (row: { id: string }) => void }
    vm.openEdit({ id: 'i10' })
    await flushPromises()
    const editorVm = wrapper.findComponent({ name: 'DocumentEditor' }).vm as unknown as { memo: string; save: (post: boolean) => Promise<void> }
    editorVm.memo = 'Receipt attached'
    await editorVm.save(false)

    expect(docSection.updateDraft).toHaveBeenCalledWith('i10', expect.objectContaining({
      lines: [expect.objectContaining({ taxCodeId: 'hst', taxAmount: 2.6 })],
    }))
    wrapper.unmount()
  })

  it('opens a pre-filled draft from a customer hand-off', async () => {
    routeQuery.current = { entry: 'new', party: 'p9' }
    const wrapper = mount(Page, { global: { stubs } })
    await flushPromises()

    const editor = wrapper.findComponent({ name: 'DocumentEditor' })
    expect(editor.exists()).toBe(true)
    expect(editor.props('entry')).toMatchObject({ partyId: 'p9' })
  })
})
