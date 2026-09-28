import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '@/api/errors'
import { helpdeskApi } from '@/api/helpdesk'
import { SERVICE_REQUEST_STATUSES } from '@/api/types'
import type { ServiceRequestSearchQuery, ServiceRequestStatus } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { PriorityBadge, RequestStatusBadge } from '@/components/AssetBadges'
import { Field, SubmitButton } from '@/components/Form'
import {
  Badge,
  CheckboxField,
  ErrorState,
  LoadingState,
  PageHeader,
  Pagination,
  SelectField,
  TextAreaField,
  formatDateTime,
  humanize,
} from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/**
 * The helpdesk queue — or, for someone who is not on the helpdesk, "My requests". The API
 * decides which: a requester's list only ever contains their own tickets.
 */
export function RequestsPage() {
  const { hasPermission } = useAuth()
  const isStaff = hasPermission(Permissions.helpdesk.assign) || hasPermission(Permissions.helpdesk.resolve)
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')

  const query: ServiceRequestSearchQuery = {
    search: params.get('search') ?? undefined,
    status: (params.get('status') as ServiceRequestStatus | null) ?? undefined,
    assignedToMe: params.get('assignedToMe') === 'true' || undefined,
    unassigned: params.get('unassigned') === 'true' || undefined,
    breachedOnly: params.get('breachedOnly') === 'true' || undefined,
    includeClosed: params.get('includeClosed') === 'true' || undefined,
    sortBy: (params.get('sortBy') as ServiceRequestSearchQuery['sortBy'] | null) ?? undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }

  const requests = useResource((signal) => helpdeskApi.search(query, signal), [params.toString()])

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
        title={isStaff ? 'Helpdesk' : 'My requests'}
        subtitle={isStaff ? 'Service requests at your sites, against their SLA.' : 'Everything you have reported, and where it has got to.'}
        actions={
          <>
            {hasPermission(Permissions.helpdesk.manageSla) && (
              <Link className="button button--ghost" to="/helpdesk/settings">
                Categories and SLAs
              </Link>
            )}
            {hasPermission(Permissions.helpdesk.create) && (
              <Link className="button button--primary" to="/helpdesk/new">
                Report a problem
              </Link>
            )}
          </>
        }
      />

      <section className="card">
        <form className="filter-bar" onSubmit={handleSearch} role="search">
          <Field label="Search" placeholder="SR number or title" value={searchText} onChange={(e) => setSearchText(e.target.value)} />
          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Open</option>
            {SERVICE_REQUEST_STATUSES.map((s) => (
              <option key={s} value={s}>
                {humanize(s)}
              </option>
            ))}
          </SelectField>
          {isStaff && (
            <SelectField label="Sort by" value={query.sortBy ?? 'number'} onChange={(e) => setFilter('sortBy', e.target.value)}>
              <option value="number">Newest</option>
              <option value="resolutionDue">Resolution due</option>
              <option value="priority">Priority</option>
              <option value="status">Status</option>
            </SelectField>
          )}
          <div className="filter-bar__toggles">
            {isStaff && (
              <>
                <CheckboxField label="Assigned to me" checked={query.assignedToMe === true} onChange={(c) => setFilter('assignedToMe', c ? 'true' : undefined)} />
                <CheckboxField label="Unassigned" checked={query.unassigned === true} onChange={(c) => setFilter('unassigned', c ? 'true' : undefined)} />
                <CheckboxField label="Breached SLA" checked={query.breachedOnly === true} onChange={(c) => setFilter('breachedOnly', c ? 'true' : undefined)} />
              </>
            )}
            <CheckboxField label="Include closed" checked={query.includeClosed === true} onChange={(c) => setFilter('includeClosed', c ? 'true' : undefined)} />
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {requests.error ? (
          <div className="card__body">
            <ErrorState error={requests.error} title="Could not load requests" />
          </div>
        ) : requests.loading && !requests.data ? (
          <LoadingState />
        ) : requests.data?.items.length === 0 ? (
          <div className="empty-state">
            {isStaff ? 'Nothing matches these filters.' : 'You have not reported anything yet.'}
            {hasPermission(Permissions.helpdesk.create) && (
              <p>
                <Link to="/helpdesk/new">Report a problem</Link>
              </p>
            )}
          </div>
        ) : (
          requests.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Number</th>
                      <th scope="col">Request</th>
                      <th scope="col">Site</th>
                      {isStaff && <th scope="col">Requester</th>}
                      <th scope="col">Assigned to</th>
                      <th scope="col">Due</th>
                      <th scope="col">Priority</th>
                      <th scope="col">Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {requests.data.items.map((r) => (
                      <tr key={r.id}>
                        <td>
                          <Link className="mono" to={`/helpdesk/requests/${r.id}`}>
                            {r.reference}
                          </Link>
                        </td>
                        <td>
                          {r.title}
                          <div className="muted small">{r.categoryName}</div>
                        </td>
                        <td>
                          {r.siteCode}
                          {r.locationName && <div className="muted small">{r.locationName}</div>}
                        </td>
                        {isStaff && <td>{r.requesterName ?? '—'}</td>}
                        <td>{r.assignedToName ?? <span className="muted">Unassigned</span>}</td>
                        <td>
                          {r.resolutionDueAtUtc ? formatDateTime(r.resolutionDueAtUtc) : '—'}{' '}
                          {r.isResolutionBreached && <Badge tone="danger">Breached</Badge>}
                          {r.isPaused && <Badge>Paused</Badge>}
                        </td>
                        <td>
                          <PriorityBadge priority={r.priority} />
                        </td>
                        <td>
                          <RequestStatusBadge status={r.status} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={requests.data.page}
                  totalPages={requests.data.totalPages}
                  totalCount={requests.data.totalCount}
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

/**
 * Raising a ticket. Kept to as few fields as the problem needs, because most people
 * fill it in on a phone, standing in front of the problem.
 */
export function NewRequestPage() {
  const navigate = useNavigate()
  const { user, hasPermission } = useAuth()
  const isStaff = hasPermission(Permissions.helpdesk.assign) || hasPermission(Permissions.helpdesk.resolve)
  const sites = useResource(() => helpdeskApi.sites(), [])
  const categories = useResource(() => helpdeskApi.categories(), [])
  const [form, setForm] = useState({ title: '', description: '', siteId: '', locationId: '', categoryId: '', priority: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (form.siteId || !sites.data?.length) return
    const preferred = sites.data.find((s) => s.id === user?.primarySiteId) ?? sites.data[0]
    if (preferred) setForm((f) => ({ ...f, siteId: preferred.id }))
  }, [sites.data, form.siteId, user?.primarySiteId])

  const locations = useResource(() => (form.siteId ? helpdeskApi.locations(form.siteId) : Promise.resolve([])), [form.siteId])
  const set = (field: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [field]: e.target.value }))

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await helpdeskApi.create({
        title: form.title.trim(),
        description: form.description.trim() || null,
        siteId: form.siteId,
        locationId: form.locationId || null,
        categoryId: form.categoryId,
        priority: isStaff && form.priority ? (form.priority as 'Low' | 'Medium' | 'High' | 'Urgent') : null,
      })
      navigate(`/helpdesk/requests/${created.id}`, { replace: true })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Your request could not be sent.'))
      setBusy(false)
    }
  }

  if (sites.loading && !sites.data) return <LoadingState />

  return (
    <div className="stack">
      <p className="small">
        <Link to="/helpdesk">← Requests</Link>
      </p>
      <PageHeader title="Report a problem" subtitle="Tell us what is wrong and where. You can follow progress from My requests." />
      {error && <ErrorState error={error} title="Could not send your request" />}

      <form className="card card--narrow" onSubmit={handleSubmit} noValidate>
        <SelectField label="What is it about? *" value={form.categoryId} onChange={set('categoryId')} error={error?.fieldError('categoryId')}>
          <option value="">Choose one</option>
          {categories.data?.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </SelectField>
        <Field
          label="In a few words *"
          maxLength={200}
          placeholder="e.g. No hot water in the 2nd floor kitchen"
          value={form.title}
          onChange={set('title')}
          error={error?.fieldError('title')}
        />
        <SelectField
          label="Site *"
          value={form.siteId}
          onChange={(e) => setForm((f) => ({ ...f, siteId: e.target.value, locationId: '' }))}
          error={error?.fieldError('siteId')}
        >
          {sites.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {s.name}
            </option>
          ))}
        </SelectField>
        {(locations.data?.length ?? 0) > 0 && (
          <SelectField label="Where exactly?" value={form.locationId} onChange={set('locationId')} error={error?.fieldError('locationId')}>
            <option value="">Not sure / somewhere else</option>
            {locations.data?.map((l) => (
              <option key={l.id} value={l.id}>
                {l.name}
              </option>
            ))}
          </SelectField>
        )}
        <TextAreaField label="Anything else we should know?" rows={4} maxLength={4000} value={form.description} onChange={set('description')} />
        {isStaff && (
          <SelectField label="Priority" value={form.priority} onChange={set('priority')} hint="Leave as default to use the category's priority.">
            <option value="">Category default</option>
            <option value="Low">Low</option>
            <option value="Medium">Medium</option>
            <option value="High">High</option>
            <option value="Urgent">Urgent</option>
          </SelectField>
        )}
        <SubmitButton busy={busy} busyLabel="Sending…">
          Send request
        </SubmitButton>
      </form>
    </div>
  )
}
