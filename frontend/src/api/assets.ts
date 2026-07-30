import { request } from './client'
import { toQueryString } from './query'
import type {
  AssetCategory,
  AssetDetail,
  AssetLifecycleEvent,
  AssetSearchQuery,
  AssetStatus,
  AssetSummary,
  CreateAssetCategoryRequest,
  CreateAssetRequest,
  CreateLocationRequest,
  CreateSiteRequest,
  Location,
  PagedResult,
  Site,
  UpdateAssetCategoryRequest,
  UpdateAssetRequest,
  UpdateLocationRequest,
  UpdateSiteRequest,
} from './types'

/** One function per endpoint on `AssetsController`. */
export const assetsApi = {
  search: (query: AssetSearchQuery, signal?: AbortSignal) =>
    request<PagedResult<AssetSummary>>(`/assets${toQueryString(query)}`, signal ? { signal } : {}),

  get: (id: string) => request<AssetDetail>(`/assets/${id}`),

  history: (id: string) => request<AssetLifecycleEvent[]>(`/assets/${id}/history`),

  create: (body: CreateAssetRequest) => request<AssetDetail>('/assets', { method: 'POST', body }),

  update: (id: string, body: UpdateAssetRequest) => request<AssetDetail>(`/assets/${id}`, { method: 'PUT', body }),

  changeStatus: (id: string, status: AssetStatus, notes?: string) =>
    request<AssetDetail>(`/assets/${id}/status`, { method: 'POST', body: { status, notes } }),

  move: (id: string, siteId: string, locationId: string | null, notes?: string) =>
    request<AssetDetail>(`/assets/${id}/move`, { method: 'POST', body: { siteId, locationId, notes } }),

  retire: (id: string, reason?: string) =>
    request<AssetDetail>(`/assets/${id}/retire`, { method: 'POST', body: { reason } }),

  dispose: (id: string, reason?: string) =>
    request<AssetDetail>(`/assets/${id}/dispose`, { method: 'POST', body: { reason } }),

  categories: (includeInactive = false) =>
    request<AssetCategory[]>(`/assets/categories${toQueryString({ includeInactive: includeInactive || undefined })}`),

  createCategory: (body: CreateAssetCategoryRequest) =>
    request<AssetCategory>('/assets/categories', { method: 'POST', body }),

  updateCategory: (id: string, body: UpdateAssetCategoryRequest) =>
    request<AssetCategory>(`/assets/categories/${id}`, { method: 'PUT', body }),
}

/** One function per endpoint on `SitesController`. */
export const sitesApi = {
  /** Every site. Needs `sites.read`. */
  list: () => request<Site[]>('/sites'),

  /** The active sites the caller may act on. Needs only a session. */
  accessible: () => request<Site[]>('/sites/accessible'),

  get: (id: string) => request<Site>(`/sites/${id}`),

  create: (body: CreateSiteRequest) => request<Site>('/sites', { method: 'POST', body }),

  update: (id: string, body: UpdateSiteRequest) => request<Site>(`/sites/${id}`, { method: 'PUT', body }),

  locations: (siteId: string, includeInactive = false) =>
    request<Location[]>(`/sites/${siteId}/locations${toQueryString({ includeInactive: includeInactive || undefined })}`),

  createLocation: (siteId: string, body: CreateLocationRequest) =>
    request<Location>(`/sites/${siteId}/locations`, { method: 'POST', body }),

  updateLocation: (siteId: string, id: string, body: UpdateLocationRequest) =>
    request<Location>(`/sites/${siteId}/locations/${id}`, { method: 'PUT', body }),
}
