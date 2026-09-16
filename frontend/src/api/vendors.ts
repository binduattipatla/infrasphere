import { request } from './client'
import { toQueryString } from './query'
import type {
  AssignableVendor,
  Contract,
  ContractFields,
  PagedResult,
  VendorContactRequest,
  VendorDetail,
  VendorEvaluation,
  VendorFields,
  VendorPerformance,
  VendorSearchQuery,
  VendorStatus,
  VendorSummary,
} from './types'

/** One function per endpoint on `VendorsController`. */
export const vendorsApi = {
  search: (query: VendorSearchQuery, signal?: AbortSignal) =>
    request<PagedResult<VendorSummary>>(`/vendors${toQueryString(query)}`, signal ? { signal } : {}),

  assignable: () => request<AssignableVendor[]>('/vendors/assignable'),

  get: (id: string) => request<VendorDetail>(`/vendors/${id}`),

  create: (body: VendorFields & { code: string }) => request<VendorDetail>('/vendors', { method: 'POST', body }),

  update: (id: string, body: VendorFields & { status: VendorStatus }) =>
    request<VendorDetail>(`/vendors/${id}`, { method: 'PUT', body }),

  addContact: (id: string, body: VendorContactRequest) =>
    request<VendorDetail>(`/vendors/${id}/contacts`, { method: 'POST', body }),

  updateContact: (id: string, contactId: string, body: VendorContactRequest) =>
    request<VendorDetail>(`/vendors/${id}/contacts/${contactId}`, { method: 'PUT', body }),

  removeContact: (id: string, contactId: string) =>
    request<VendorDetail>(`/vendors/${id}/contacts/${contactId}`, { method: 'DELETE' }),

  createContract: (id: string, body: ContractFields & { reference: string }) =>
    request<Contract>(`/vendors/${id}/contracts`, { method: 'POST', body }),

  updateContract: (contractId: string, body: ContractFields) =>
    request<Contract>(`/vendors/contracts/${contractId}`, { method: 'PUT', body }),

  terminateContract: (contractId: string, reason: string) =>
    request<Contract>(`/vendors/contracts/${contractId}/terminate`, { method: 'POST', body: { reason } }),

  evaluate: (
    id: string,
    body: {
      periodStart: string
      periodEnd: string
      qualityScore: number
      timelinessScore: number
      costScore: number
      safetyScore: number
      comments?: string | null
    },
  ) => request<VendorEvaluation>(`/vendors/${id}/evaluations`, { method: 'POST', body }),

  performance: (id: string, from?: string, to?: string) =>
    request<VendorPerformance>(`/vendors/${id}/performance${toQueryString({ from, to })}`),
}
