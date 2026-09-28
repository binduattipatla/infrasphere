import { request } from './client'
import { toQueryString } from './query'
import type {
  AttestationOutcome,
  AuditLogEntry,
  ComplianceStatus,
  ComplianceSummary,
  ObligationDetail,
  ObligationFields,
  ObligationSummary,
  PagedResult,
} from './types'

/** One function per endpoint on `ComplianceController`. */
export const complianceApi = {
  search: (query: { search?: string; siteId?: string; regime?: string; status?: ComplianceStatus; includeInactive?: boolean; page?: number; pageSize?: number }, signal?: AbortSignal) =>
    request<PagedResult<ObligationSummary>>(`/compliance/obligations${toQueryString(query)}`, signal ? { signal } : {}),

  summary: () => request<ComplianceSummary>('/compliance/summary'),

  get: (id: string) => request<ObligationDetail>(`/compliance/obligations/${id}`),

  create: (body: ObligationFields & { code: string; siteId: string }) =>
    request<ObligationDetail>('/compliance/obligations', { method: 'POST', body }),

  update: (id: string, body: ObligationFields & { isActive: boolean }) =>
    request<ObligationDetail>(`/compliance/obligations/${id}`, { method: 'PUT', body }),

  attest: (
    id: string,
    body: { performedOn: string; outcome: AttestationOutcome; performedBy?: string | null; evidenceReference: string; notes?: string | null; raiseWorkOrder: boolean },
  ) => request<ObligationDetail>(`/compliance/obligations/${id}/attestations`, { method: 'POST', body }),

  auditTrail: (
    query: { eventType?: string; actorEmail?: string; entityType?: string; entityId?: string; succeeded?: boolean; fromUtc?: string; toUtc?: string; page?: number; pageSize?: number },
    signal?: AbortSignal,
  ) => request<PagedResult<AuditLogEntry>>(`/compliance/audit-trail${toQueryString(query)}`, signal ? { signal } : {}),
}
