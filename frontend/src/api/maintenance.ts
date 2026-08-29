import { request } from './client'
import { toQueryString } from './query'
import type {
  AddWorkOrderLogRequest,
  Assignee,
  CreateMaintenancePlanRequest,
  CreateWorkOrderRequest,
  MaintenancePlan,
  PagedResult,
  PpmGenerationResult,
  UpdateMaintenancePlanRequest,
  UpdateWorkOrderRequest,
  WorkOrderAction,
  WorkOrderActionRequest,
  WorkOrderDetail,
  WorkOrderSearchQuery,
  WorkOrderSummary,
} from './types'

const base = '/maintenance'

/** The endpoint for each action: `Approve` → `/approve`. */
const ACTION_PATHS: Record<WorkOrderAction, string> = {
  Approve: 'approve',
  Reject: 'reject',
  Assign: 'assign',
  Start: 'start',
  Hold: 'hold',
  Resume: 'resume',
  Complete: 'complete',
  Verify: 'verify',
  Reopen: 'reopen',
  Close: 'close',
  Cancel: 'cancel',
}

/** One function per endpoint on `MaintenanceController`. */
export const maintenanceApi = {
  search: (query: WorkOrderSearchQuery, signal?: AbortSignal) =>
    request<PagedResult<WorkOrderSummary>>(`${base}/work-orders${toQueryString(query)}`, signal ? { signal } : {}),

  get: (id: string) => request<WorkOrderDetail>(`${base}/work-orders/${id}`),

  create: (body: CreateWorkOrderRequest) => request<WorkOrderDetail>(`${base}/work-orders`, { method: 'POST', body }),

  update: (id: string, body: UpdateWorkOrderRequest) =>
    request<WorkOrderDetail>(`${base}/work-orders/${id}`, { method: 'PUT', body }),

  act: (id: string, action: WorkOrderAction, body: WorkOrderActionRequest = {}) =>
    request<WorkOrderDetail>(`${base}/work-orders/${id}/${ACTION_PATHS[action]}`, { method: 'POST', body }),

  addLog: (id: string, body: AddWorkOrderLogRequest) =>
    request<WorkOrderDetail>(`${base}/work-orders/${id}/logs`, { method: 'POST', body }),

  setTask: (id: string, taskId: string, isDone: boolean) =>
    request<WorkOrderDetail>(`${base}/work-orders/${id}/tasks/${taskId}`, { method: 'PUT', body: { isDone } }),

  assignees: (siteId: string) => request<Assignee[]>(`${base}/assignees${toQueryString({ siteId })}`),

  plans: (siteId?: string) => request<MaintenancePlan[]>(`${base}/plans${toQueryString({ siteId })}`),

  plan: (id: string) => request<MaintenancePlan>(`${base}/plans/${id}`),

  createPlan: (body: CreateMaintenancePlanRequest) => request<MaintenancePlan>(`${base}/plans`, { method: 'POST', body }),

  updatePlan: (id: string, body: UpdateMaintenancePlanRequest) =>
    request<MaintenancePlan>(`${base}/plans/${id}`, { method: 'PUT', body }),

  generate: () => request<PpmGenerationResult>(`${base}/plans/generate`, { method: 'POST' }),
}
