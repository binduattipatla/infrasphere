import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { spaceApi } from '@/api/space'
import { WORKSPACE_TYPES } from '@/api/types'
import type { Workspace, WorkspaceType } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { Badge, ErrorState, LoadingState, PageHeader, SelectField, formatDate, humanize } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

function percent(value: number | undefined): string {
  return value == null ? '—' : `${value}%`
}

/**
 * Space for one site: how much there is, how much is allocated, and how much is actually
 * used — and the workspaces themselves, with who holds them today.
 */
export function SpacePage() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.space.manage)
  const [params, setParams] = useSearchParams()
  const sites = useResource(() => sitesApi.accessible(), [])
  const siteId = params.get('siteId') ?? sites.data?.[0]?.id ?? ''
  const [range, setRange] = useState({ from: '', to: '' })

  const utilisation = useResource(
    () => (siteId ? spaceApi.utilisation(siteId, range.from || undefined, range.to || undefined) : Promise.resolve(null)),
    [siteId, range.from, range.to],
  )
  const workspaces = useResource(() => (siteId ? spaceApi.workspaces(siteId) : Promise.resolve([])), [siteId])
  const locations = useResource(() => (siteId ? sitesApi.locations(siteId) : Promise.resolve([])), [siteId])
  const [allocating, setAllocating] = useState<Workspace | null>(null)

  function refresh() {
    workspaces.reload()
    utilisation.reload()
  }

  if (sites.loading && !sites.data) return <LoadingState />
  if (sites.data?.length === 0) {
    return (
      <div className="stack">
        <PageHeader title="Space" />
        <Alert tone="info">
          <p>You do not have access to any site.</p>
        </Alert>
      </div>
    )
  }

  const u = utilisation.data

  return (
    <div className="stack">
      <PageHeader
        title="Space"
        subtitle="Workspaces sit in the locations set up under Sites. Utilisation is headcount against the seats there."
        actions={
          <SelectField label="Site" value={siteId} onChange={(e) => setParams({ siteId: e.target.value })}>
            {sites.data?.map((s) => (
              <option key={s.id} value={s.id}>
                {s.code} — {s.name}
              </option>
            ))}
          </SelectField>
        }
      />

      <section className="card">
        <div className="card__body--row">
          <h2 className="card__title">Utilisation</h2>
          <div className="form-row">
            <Field label="From" type="date" value={range.from} onChange={(e) => setRange({ ...range, from: e.target.value })} />
            <Field label="To" type="date" value={range.to} onChange={(e) => setRange({ ...range, to: e.target.value })} />
          </div>
        </div>
        {utilisation.error ? (
          <ErrorState error={utilisation.error} />
        ) : !u ? (
          <LoadingState />
        ) : (
          <>
            <p className="muted small">
              {formatDate(u.from)} – {formatDate(u.to)}
            </p>
            <dl className="detail-grid">
              <div>
                <dt>Workspaces</dt>
                <dd className="stat">{u.workspaces}</dd>
              </div>
              <div>
                <dt>Seats</dt>
                <dd className="stat">{u.capacity}</dd>
              </div>
              <div>
                <dt>Allocated today</dt>
                <dd className="stat">{percent(u.allocationPercent)}</dd>
              </div>
            </dl>
            {u.locations.length > 0 && (
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Location</th>
                      <th scope="col">Seats</th>
                      <th scope="col">Allocated</th>
                      <th scope="col">Readings</th>
                      <th scope="col">Average</th>
                      <th scope="col">Peak</th>
                    </tr>
                  </thead>
                  <tbody>
                    {u.locations.map((l) => (
                      <tr key={l.locationId}>
                        <td>
                          {l.locationName}
                          <div className="muted small mono">{l.locationPath}</div>
                        </td>
                        <td>{l.capacity}</td>
                        <td>
                          {l.allocatedWorkspaces} of {l.workspaces}
                        </td>
                        <td>{l.readings}</td>
                        <td>
                          {l.averageOccupants ?? '—'} <span className="muted small">({percent(l.averageUtilisationPercent)})</span>
                        </td>
                        <td>
                          {l.peakOccupants ?? '—'} <span className="muted small">({percent(l.peakUtilisationPercent)})</span>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </>
        )}
      </section>

      {allocating && <AllocateCard workspace={allocating} onCancel={() => setAllocating(null)} onSaved={() => { setAllocating(null); refresh() }} />}

      <section className="card card--flush">
        <div className="card__body">
          <h2 className="card__title">Workspaces</h2>
        </div>
        {workspaces.error ? (
          <div className="card__body">
            <ErrorState error={workspaces.error} />
          </div>
        ) : workspaces.loading && !workspaces.data ? (
          <LoadingState />
        ) : workspaces.data?.length === 0 ? (
          <div className="empty-state">No workspaces at this site yet.</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Workspace</th>
                  <th scope="col">Type</th>
                  <th scope="col">Location</th>
                  <th scope="col">Seats</th>
                  <th scope="col">Held by today</th>
                  {canManage && <th scope="col" aria-label="Actions" />}
                </tr>
              </thead>
              <tbody>
                {workspaces.data?.map((w) => (
                  <WorkspaceRow key={w.id} workspace={w} canManage={canManage} onAllocate={() => setAllocating(w)} onChanged={refresh} />
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {canManage && siteId && (
        <div className="form-grid form-grid--top">
          <CreateWorkspaceCard siteId={siteId} locations={locations.data ?? []} onSaved={refresh} />
          <OccupancyCard locations={locations.data ?? []} onSaved={() => utilisation.reload()} />
        </div>
      )}
    </div>
  )
}

function WorkspaceRow({ workspace: w, canManage, onAllocate, onChanged }: { workspace: Workspace; canManage: boolean; onAllocate: () => void; onChanged: () => void }) {
  const [error, setError] = useState<unknown>(null)
  const full = w.currentAllocations.length >= w.capacity

  async function release(allocationId: string) {
    if (!window.confirm('End this allocation today?')) return
    try {
      await spaceApi.endAllocation(w.id, allocationId)
      onChanged()
    } catch (cause) {
      setError(cause)
    }
  }

  return (
    <tr className={w.isActive ? undefined : 'row--inactive'}>
      <td>
        {w.name} {!w.isActive && <Badge>Out of use</Badge>}
        <div className="muted small mono">{w.code}</div>
      </td>
      <td>{humanize(w.type)}</td>
      <td className="mono small">{w.locationPath}</td>
      <td>{w.capacity}</td>
      <td>
        {w.currentAllocations.length === 0 ? (
          <span className="muted">Free</span>
        ) : (
          w.currentAllocations.map((a) => (
            <div key={a.id}>
              {[a.userName, a.team].filter(Boolean).join(' · ')}{' '}
              <span className="muted small">
                since {formatDate(a.startsOn)}
                {a.endsOn ? `, until ${formatDate(a.endsOn)}` : ''}
              </span>{' '}
              {canManage && (
                <button type="button" className="link-button small" onClick={() => void release(a.id)}>
                  End
                </button>
              )}
            </div>
          ))
        )}
        {error !== null && <ErrorState error={error} />}
      </td>
      {canManage && (
        <td className="table__actions">
          {w.isActive && !full && (
            <button type="button" className="link-button" onClick={onAllocate}>
              Allocate
            </button>
          )}
        </td>
      )}
    </tr>
  )
}

function AllocateCard({ workspace, onCancel, onSaved }: { workspace: Workspace; onCancel: () => void; onSaved: () => void }) {
  const [form, setForm] = useState({ team: '', startsOn: new Date().toISOString().slice(0, 10), endsOn: '', notes: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await spaceApi.allocate(workspace.id, {
        team: form.team.trim() || null,
        startsOn: form.startsOn,
        endsOn: form.endsOn || null,
        notes: form.notes.trim() || null,
      })
      onSaved()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The allocation could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card card--accent">
      <h2 className="card__title">Allocate {workspace.name}</h2>
      {error && <ErrorState error={error} title="Could not allocate" />}
      <form onSubmit={submit} className="form-narrow" noValidate>
        <Field label="Team or person *" maxLength={150} placeholder="e.g. Finance, or a name" value={form.team} onChange={(e) => setForm({ ...form, team: e.target.value })} error={error?.fieldError('userId')} />
        <div className="form-grid">
          <Field label="From *" type="date" value={form.startsOn} onChange={(e) => setForm({ ...form, startsOn: e.target.value })} />
          <Field label="Until" type="date" hint="Leave blank for open-ended." value={form.endsOn} onChange={(e) => setForm({ ...form, endsOn: e.target.value })} error={error?.fieldError('endsOn')} />
        </div>
        <Field label="Notes" maxLength={400} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Saving…">
            Allocate
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  )
}

function CreateWorkspaceCard({ siteId, locations, onSaved }: { siteId: string; locations: Array<{ id: string; code: string; name: string; depth: number; isActive: boolean }>; onSaved: () => void }) {
  const [form, setForm] = useState({ locationId: '', code: '', name: '', type: 'Desk' as WorkspaceType, capacity: '1' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (!form.locationId && locations[0]) setForm((f) => ({ ...f, locationId: locations[0]!.id }))
  }, [locations, form.locationId])

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await spaceApi.createWorkspace({
        siteId,
        locationId: form.locationId,
        code: form.code.trim(),
        name: form.name.trim(),
        type: form.type,
        capacity: Number(form.capacity) || 1,
      })
      setForm((f) => ({ ...f, code: '', name: '' }))
      onSaved()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The workspace could not be created.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2 className="card__title">Add a workspace</h2>
      {locations.length === 0 && <p className="muted">Add locations to this site first, under Sites.</p>}
      {error && <ErrorState error={error} title="Could not add the workspace" />}
      <form onSubmit={submit} noValidate>
        <SelectField label="Location *" value={form.locationId} onChange={(e) => setForm({ ...form, locationId: e.target.value })} error={error?.fieldError('locationId')}>
          {locations.filter((l) => l.isActive).map((l) => (
            <option key={l.id} value={l.id}>
              {'  '.repeat(l.depth)}
              {l.code} — {l.name}
            </option>
          ))}
        </SelectField>
        <Field label="Code *" maxLength={64} value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} error={error?.fieldError('code')} />
        <Field label="Name *" maxLength={200} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={error?.fieldError('name')} />
        <SelectField label="Type" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as WorkspaceType })}>
          {WORKSPACE_TYPES.map((t) => (
            <option key={t} value={t}>
              {humanize(t)}
            </option>
          ))}
        </SelectField>
        <Field label="Seats" type="number" min="1" value={form.capacity} onChange={(e) => setForm({ ...form, capacity: e.target.value })} />
        <SubmitButton busy={busy} busyLabel="Adding…">
          Add workspace
        </SubmitButton>
      </form>
    </section>
  )
}

function OccupancyCard({ locations, onSaved }: { locations: Array<{ id: string; code: string; name: string; depth: number }>; onSaved: () => void }) {
  const now = new Date()
  const local = new Date(now.getTime() - now.getTimezoneOffset() * 60_000).toISOString().slice(0, 16)
  const [form, setForm] = useState({ locationId: '', observedAt: local, occupants: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (!form.locationId && locations[0]) setForm((f) => ({ ...f, locationId: locations[0]!.id }))
  }, [locations, form.locationId])

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      await spaceApi.recordOccupancy({
        locationId: form.locationId,
        observedAtUtc: new Date(form.observedAt).toISOString(),
        occupants: Number(form.occupants) || 0,
        source: 'Manual',
      })
      setNotice('Headcount recorded.')
      setForm((f) => ({ ...f, occupants: '' }))
      onSaved()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The headcount could not be recorded.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2 className="card__title">Record a headcount</h2>
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not record the headcount" />}
      <form onSubmit={submit} noValidate>
        <SelectField label="Location *" value={form.locationId} onChange={(e) => setForm({ ...form, locationId: e.target.value })}>
          {locations.map((l) => (
            <option key={l.id} value={l.id}>
              {'  '.repeat(l.depth)}
              {l.code} — {l.name}
            </option>
          ))}
        </SelectField>
        <Field label="When *" type="datetime-local" value={form.observedAt} onChange={(e) => setForm({ ...form, observedAt: e.target.value })} error={error?.fieldError('observedAtUtc')} />
        <Field label="People present *" type="number" min="0" value={form.occupants} onChange={(e) => setForm({ ...form, occupants: e.target.value })} />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Record
        </SubmitButton>
      </form>
    </section>
  )
}
