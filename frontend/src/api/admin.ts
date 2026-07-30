import { request } from './client'
import { toQueryString } from './query'
import type {
  CreateUserRequest,
  PagedResult,
  PermissionModule,
  RoleDetail,
  RoleSummary,
  UpdateUserRequest,
  UserDetail,
  UserSearchQuery,
  UserStatus,
  UserSummary,
} from './types'

/** One function per endpoint on `UsersController`. */
export const usersApi = {
  search: (query: UserSearchQuery, signal?: AbortSignal) =>
    request<PagedResult<UserSummary>>(`/users${toQueryString(query)}`, signal ? { signal } : {}),

  get: (id: string) => request<UserDetail>(`/users/${id}`),

  create: (body: CreateUserRequest) => request<UserDetail>('/users', { method: 'POST', body }),

  update: (id: string, body: UpdateUserRequest) => request<UserDetail>(`/users/${id}`, { method: 'PUT', body }),

  setStatus: (id: string, status: UserStatus, reason?: string) =>
    request<UserDetail>(`/users/${id}/status`, { method: 'PUT', body: { status, reason } }),

  /** Replaces the user's roles with exactly this set. */
  setRoles: (id: string, roles: string[]) =>
    request<UserDetail>(`/users/${id}/roles`, { method: 'PUT', body: { roles } }),
}

/** One function per endpoint on `RolesController`. */
export const rolesApi = {
  list: () => request<RoleSummary[]>('/roles'),

  get: (id: string) => request<RoleDetail>(`/roles/${id}`),

  permissions: () => request<PermissionModule[]>('/roles/permissions'),

  create: (body: { name: string; description?: string | null; permissions: string[] }) =>
    request<RoleDetail>('/roles', { method: 'POST', body }),

  update: (id: string, body: { name: string; description?: string | null }) =>
    request<RoleDetail>(`/roles/${id}`, { method: 'PUT', body }),

  /** Replaces the role's permissions with exactly this set. */
  setPermissions: (id: string, permissions: string[]) =>
    request<RoleDetail>(`/roles/${id}/permissions`, { method: 'PUT', body: { permissions } }),

  remove: (id: string) => request<void>(`/roles/${id}`, { method: 'DELETE' }),
}
