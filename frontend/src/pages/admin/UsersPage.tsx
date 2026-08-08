import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { rolesApi, usersApi } from '@/api/admin'
import { USER_STATUSES } from '@/api/types'
import type { UserSearchQuery, UserStatus } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { UserStatusBadge } from '@/components/AssetBadges'
import { Field } from '@/components/Form'
import { ErrorState, LoadingState, PageHeader, Pagination, SelectField, formatDateTime, humanize } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

export function UsersPage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')

  const query: UserSearchQuery = {
    search: params.get('search') ?? undefined,
    status: (params.get('status') as UserStatus | null) ?? undefined,
    role: params.get('role') ?? undefined,
    sortBy: (params.get('sortBy') as UserSearchQuery['sortBy'] | null) ?? undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }

  const users = useResource((signal) => usersApi.search(query, signal), [params.toString()])
  // Roles are only offered as a filter to someone who may read them.
  const roles = useResource(
    () => (hasPermission(Permissions.roles.read) ? rolesApi.list() : Promise.resolve([])),
    [],
  )

  function setFilter(name: string, value: string | undefined) {
    const next = new URLSearchParams(params)
    if (value) next.set(name, value)
    else next.delete(name)
    if (name !== 'page') next.delete('page')
    setParams(next, { replace: name !== 'page' })
  }

  function handleSearch(event: FormEvent) {
    event.preventDefault()
    setFilter('search', searchText.trim() || undefined)
  }

  return (
    <div className="stack">
      <PageHeader
        title="Users"
        subtitle="Accounts, their roles, and the sites they can act on."
        actions={
          hasPermission(Permissions.users.create) && (
            <Link className="button button--primary" to="/admin/users/new">
              New user
            </Link>
          )
        }
      />

      <section className="card">
        <form className="filter-bar" onSubmit={handleSearch} role="search">
          <Field
            label="Search"
            placeholder="Name, email or employee number"
            value={searchText}
            onChange={(e) => setSearchText(e.target.value)}
          />
          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Any status</option>
            {USER_STATUSES.map((s) => (
              <option key={s} value={s}>
                {humanize(s)}
              </option>
            ))}
          </SelectField>
          {(roles.data?.length ?? 0) > 0 && (
            <SelectField label="Role" value={query.role ?? ''} onChange={(e) => setFilter('role', e.target.value || undefined)}>
              <option value="">Any role</option>
              {roles.data?.map((r) => (
                <option key={r.id} value={r.name}>
                  {r.name}
                </option>
              ))}
            </SelectField>
          )}
          <SelectField label="Sort by" value={query.sortBy ?? 'name'} onChange={(e) => setFilter('sortBy', e.target.value)}>
            <option value="name">Name</option>
            <option value="email">Email</option>
            <option value="createdAt">Created</option>
            <option value="lastLogin">Last sign-in</option>
          </SelectField>
          <div className="filter-bar__toggles">
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {users.error ? (
          <div className="card__body">
            <ErrorState error={users.error} title="Could not load users" />
          </div>
        ) : users.loading && !users.data ? (
          <LoadingState label="Loading users…" />
        ) : users.data?.items.length === 0 ? (
          <div className="empty-state">No users match these filters.</div>
        ) : (
          users.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Name</th>
                      <th scope="col">Email</th>
                      <th scope="col">Roles</th>
                      <th scope="col">Primary site</th>
                      <th scope="col">Status</th>
                      <th scope="col">Last sign-in</th>
                    </tr>
                  </thead>
                  <tbody>
                    {users.data.items.map((u) => (
                      <tr key={u.id}>
                        <td>
                          <Link to={`/admin/users/${u.id}`}>{u.fullName || u.email}</Link>
                          {u.jobTitle && <div className="muted small">{u.jobTitle}</div>}
                        </td>
                        <td>{u.email}</td>
                        <td>{u.roles.length > 0 ? u.roles.join(', ') : <span className="muted">None</span>}</td>
                        <td>{u.primarySiteName ?? '—'}</td>
                        <td>
                          <UserStatusBadge status={u.status} />
                        </td>
                        <td>{u.lastLoginAtUtc ? formatDateTime(u.lastLoginAtUtc) : <span className="muted">Never</span>}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={users.data.page}
                  totalPages={users.data.totalPages}
                  totalCount={users.data.totalCount}
                  onChange={(page) => setFilter('page', String(page))}
                />
              </div>
            </>
          )
        )}
      </section>
    </div>
  )
}
