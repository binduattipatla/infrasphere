import { request } from './client'
import { toQueryString } from './query'
import type {
  Assignee,
  CreateServiceRequestRequest,
  NamedOption,
  PagedResult,
  RequestCategory,
  ServiceRequestAction,
  ServiceRequestDetail,
  ServiceRequestSearchQuery,
  ServiceRequestSummary,
  SlaPolicy,
  WorkOrderPriority,
} from './types'

const base = '/helpdesk'

const ACTION_PATHS: Record<ServiceRequestAction, string> = {
  Assign: 'assign',
  Start: 'start',
  AwaitRequester: 'await-requester',
  AwaitParts: 'await-parts',
  Resume: 'resume',
  Resolve: 'resolve',
  Reopen: 'reopen',
  Close: 'close',
  Cancel: 'cancel',
}

/** One function per endpoint on `HelpdeskController`. */
export const helpdeskApi = {
  search: (query: ServiceRequestSearchQuery, signal?: AbortSignal) =>
    request<PagedResult<ServiceRequestSummary>>(`${base}/requests${toQueryString(query)}`, signal ? { signal } : {}),

  get: (id: string) => request<ServiceRequestDetail>(`${base}/requests/${id}`),

  create: (body: CreateServiceRequestRequest) => request<ServiceRequestDetail>(`${base}/requests`, { method: 'POST', body }),

  act: (id: string, action: ServiceRequestAction, body: { notes?: string | null; assigneeUserId?: string | null } = {}) =>
    request<ServiceRequestDetail>(`${base}/requests/${id}/${ACTION_PATHS[action]}`, { method: 'POST', body }),

  comment: (id: string, body: string, isInternal: boolean) =>
    request<ServiceRequestDetail>(`${base}/requests/${id}/comments`, { method: 'POST', body: { body, isInternal } }),

  rate: (id: string, rating: number, comment?: string | null) =>
    request<ServiceRequestDetail>(`${base}/requests/${id}/rating`, { method: 'POST', body: { rating, comment } }),

  escalate: (id: string, body: { title?: string | null; description?: string | null; priority?: WorkOrderPriority | null } = {}) =>
    request<ServiceRequestDetail>(`${base}/requests/${id}/escalate`, { method: 'POST', body }),

  sites: () => request<NamedOption[]>(`${base}/sites`),

  locations: (siteId: string) => request<NamedOption[]>(`${base}/sites/${siteId}/locations`),

  agents: (siteId: string) => request<Assignee[]>(`${base}/agents${toQueryString({ siteId })}`),

  categories: (includeInactive = false) =>
    request<RequestCategory[]>(`${base}/categories${toQueryString({ includeInactive: includeInactive || undefined })}`),

  createCategory: (body: Omit<RequestCategory, 'id'>) => request<RequestCategory>(`${base}/categories`, { method: 'POST', body }),

  updateCategory: (id: string, body: Omit<RequestCategory, 'id'>) =>
    request<RequestCategory>(`${base}/categories/${id}`, { method: 'PUT', body }),

  policies: () => request<SlaPolicy[]>(`${base}/sla-policies`),

  createPolicy: (body: Omit<SlaPolicy, 'id' | 'categoryName'>) => request<SlaPolicy>(`${base}/sla-policies`, { method: 'POST', body }),

  updatePolicy: (id: string, body: Omit<SlaPolicy, 'id' | 'categoryName'>) =>
    request<SlaPolicy>(`${base}/sla-policies/${id}`, { method: 'PUT', body }),

  deletePolicy: (id: string) => request<void>(`${base}/sla-policies/${id}`, { method: 'DELETE' }),
}
