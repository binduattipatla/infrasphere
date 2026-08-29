import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { sitesApi } from '@/api/assets'
import { maintenanceApi } from '@/api/maintenance'
import { WORK_ORDER_PRIORITIES, WORK_ORDER_STATUSES, WORK_ORDER_TYPES } from '@/api/types'
import type { WorkOrderPriority, WorkOrderSearchQuery, WorkOrderStatus, WorkOrderType } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { PriorityBadge, WorkOrderStatusBadge } from '@/components/AssetBadges'
import { Field } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, Pagination, SelectField, formatDateTime, humanize } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/** The work queue. Filters live in the URL, as on the asset register. */
export function WorkOrdersPage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')

  const query: WorkOrderSearchQuery = {
    search: params.get('search') ?? undefined,
    siteId: params.get('siteId') ?? undefined,
    assetId: params.get('assetId') ?? undefined,
    status: (params.get('status') as WorkOrderStatus | null) ?? undefined,
    priority: (params.get('priority') as WorkOrderPriority | null) ?? undefined,
    type: (params.get('type') as WorkOrderType | null) ?? undefined,
    assignedToMe: params.get('assignedToMe') === 'true' || undefined,
    overdueOnly: params.get('overdueOnly') === 'true' || undefined,
    includeClosed: params.get('includeClosed') === 'true' || undefined,
    sortBy: (params.get('sortBy') as WorkOrderSearchQuery['sortBy'] | null) ?? undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }

  const workOrders = useResource((signal) => maintenanceApi.search(query, signal), [params.toString()])
  const sites = useResource(() => sitesApi.accessible(), [])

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
        title="Work orders"
        subtitle="Reactive and planned maintenance at the sites you have access to."
        actions={
          <>
            <Link className="button button--ghost" to="/maintenance/plans">
              Maintenance plans
            </Link>
            {hasPermission(Permissions.maintenance.create) && (
              <Link className="button button--primary" to="/maintenance/new">
                New work order
              </Link>
            )}
          </>
        }
      />

      <section className="card">
        <form className="filter-bar" onSubmit={handleSearch} role="search">
          <Field label="Search" placeholder="WO number or title" value={searchText} onChange={(e) => setSearchText(e.target.value)} />
          <SelectField label="Site" value={query.siteId ?? ''} onChange={(e) => setFilter('siteId', e.target.value || undefined)}>
            <option value="">All my sites</option>
            {sites.data?.map((s) => (
              <option key={s.id} value={s.id}>
                {s.code} — {s.name}
              </option>
            ))}
          </SelectField>
          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Open and recent</option>
            {WORK_ORDER_STATUSES.map((s) => (
              <option key={s} value={s}>
                {humanize(s)}
              </option>
            ))}
          </SelectField>
          <SelectField label="Priority" value={query.priority ?? ''} onChange={(e) => setFilter('priority', e.target.value || undefined)}>
            <option value="">Any priority</option>
            {WORK_ORDER_PRIORITIES.map((p) => (
              <option key={p} value={p}>
                {p}
              </option>
            ))}
          </SelectField>
          <SelectField label="Type" value={query.type ?? ''} onChange={(e) => setFilter('type', e.target.value || undefined)}>
            <option value="">Any type</option>
            {WORK_ORDER_TYPES.map((t) => (
              <option key={t} value={t}>
                {t}
              </option>
            ))}
          </SelectField>
          <SelectField label="Sort by" value={query.sortBy ?? 'number'} onChange={(e) => setFilter('sortBy', e.target.value)}>
            <option value="number">Newest</option>
            <option value="dueAt">Due date</option>
            <option value="priority">Priority</option>
            <option value="status">Status</option>
          </SelectField>
          <div className="filter-bar__toggles">
            <CheckboxField label="Assigned to me" checked={query.assignedToMe === true} onChange={(c) => setFilter('assignedToMe', c ? 'true' : undefined)} />
            <CheckboxField label="Overdue only" checked={query.overdueOnly === true} onChange={(c) => setFilter('overdueOnly', c ? 'true' : undefined)} />
            <CheckboxField label="Include closed" checked={query.includeClosed === true} onChange={(c) => setFilter('includeClosed', c ? 'true' : undefined)} />
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {workOrders.error ? (
          <div className="card__body">
            <ErrorState error={workOrders.error} title="Could not load work orders" />
          </div>
        ) : workOrders.loading && !workOrders.data ? (
          <LoadingState label="Loading work orders…" />
        ) : workOrders.data?.items.length === 0 ? (
          <div className="empty-state">No work orders match these filters.</div>
        ) : (
          workOrders.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Number</th>
                      <th scope="col">Title</th>
                      <th scope="col">Asset</th>
                      <th scope="col">Site</th>
                      <th scope="col">Assigned to</th>
                      <th scope="col">Due</th>
                      <th scope="col">Priority</th>
                      <th scope="col">Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {workOrders.data.items.map((w) => (
                      <tr key={w.id}>
                        <td>
                          <Link className="mono" to={`/maintenance/work-orders/${w.id}`}>
                            {w.reference}
                          </Link>
                        </td>
                        <td>
                          {w.title}
                          <div className="muted small">{w.type}</div>
                        </td>
                        <td>{w.assetTag ? <span className="mono small">{w.assetTag}</span> : <span className="muted">—</span>}</td>
                        <td>{w.siteCode}</td>
                        <td>{w.assignedToName ?? w.assignedVendorName ?? <span className="muted">Unassigned</span>}</td>
                        <td>
                          {w.dueAtUtc ? formatDateTime(w.dueAtUtc) : '—'} {w.isOverdue && <Badge tone="danger">Overdue</Badge>}
                        </td>
                        <td>
                          <PriorityBadge priority={w.priority} />
                        </td>
                        <td>
                          <WorkOrderStatusBadge status={w.status} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={workOrders.data.page}
                  totalPages={workOrders.data.totalPages}
                  totalCount={workOrders.data.totalCount}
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
