import { request } from './client'
import { toQueryString } from './query'
import type { SpaceAllocation, Utilisation, Workspace, WorkspaceType } from './types'

interface WorkspaceFields {
  locationId: string
  name: string
  type: WorkspaceType
  capacity: number
}

/** One function per endpoint on `SpaceController`. */
export const spaceApi = {
  workspaces: (siteId: string, locationId?: string) => request<Workspace[]>(`/space/workspaces${toQueryString({ siteId, locationId })}`),

  createWorkspace: (body: WorkspaceFields & { siteId: string; code: string }) =>
    request<Workspace>('/space/workspaces', { method: 'POST', body }),

  updateWorkspace: (id: string, body: WorkspaceFields & { isActive: boolean }) =>
    request<Workspace>(`/space/workspaces/${id}`, { method: 'PUT', body }),

  allocations: (id: string) => request<SpaceAllocation[]>(`/space/workspaces/${id}/allocations`),

  allocate: (id: string, body: { userId?: string | null; team?: string | null; startsOn: string; endsOn?: string | null; notes?: string | null }) =>
    request<Workspace>(`/space/workspaces/${id}/allocations`, { method: 'POST', body }),

  endAllocation: (id: string, allocationId: string, endsOn?: string) =>
    request<Workspace>(`/space/workspaces/${id}/allocations/${allocationId}/end`, { method: 'POST', body: { endsOn } }),

  recordOccupancy: (body: { locationId: string; observedAtUtc: string; occupants: number; source: 'Manual' | 'Sensor' | 'Badge' }) =>
    request<void>('/space/occupancy', { method: 'POST', body }),

  utilisation: (siteId: string, from?: string, to?: string) => request<Utilisation>(`/space/utilisation${toQueryString({ siteId, from, to })}`),
}
