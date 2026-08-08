import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { LOCATION_TYPES } from '@/api/types'
import type { Location, LocationType, Site } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, SelectField, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'
import { EMPTY_SITE, SiteFieldInputs, toSiteFields } from './SitesPage'
import type { SiteFormState } from './SitesPage'

function toForm(site: Site): SiteFormState {
  return {
    ...EMPTY_SITE,
    name: site.name,
    addressLine1: site.addressLine1 ?? '',
    addressLine2: site.addressLine2 ?? '',
    city: site.city ?? '',
    state: site.state ?? '',
    postalCode: site.postalCode ?? '',
    country: site.country ?? '',
    timezoneId: site.timezoneId,
    grossAreaSqFt: site.grossAreaSqFt != null ? String(site.grossAreaSqFt) : '',
  }
}

export function SiteDetailPage() {
  const { id = '' } = useParams()
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.sites.manage)
  const site = useResource(() => sitesApi.get(id), [id])
  const [showInactive, setShowInactive] = useState(false)
  const locations = useResource(() => sitesApi.locations(id, showInactive), [id, showInactive])

  if (site.loading && !site.data) return <LoadingState />
  if (site.error || !site.data) return <ErrorState error={site.error} title="Could not load this site" />

  return (
    <div className="stack">
      <p className="small">
        <Link to="/admin/sites">← Sites</Link>
      </p>

      <PageHeader
        title={
          <>
            <span className="mono">{site.data.code}</span> · {site.data.name}
          </>
        }
        subtitle={site.data.isActive ? undefined : 'Inactive: its assets and history remain, but nothing new can be registered here.'}
        actions={
          <Link className="button button--ghost" to={`/assets?siteId=${site.data.id}`}>
            View assets
          </Link>
        }
      />

      {canManage && <EditSiteCard site={site.data} onSaved={site.setData} />}

      <section className="card card--flush">
        <div className="card__body card__body--row">
          <h2 className="card__title">Locations</h2>
          <CheckboxField label="Show inactive" checked={showInactive} onChange={setShowInactive} />
        </div>
        {locations.loading && !locations.data ? (
          <LoadingState />
        ) : locations.error ? (
          <div className="card__body">
            <ErrorState error={locations.error} />
          </div>
        ) : locations.data?.length === 0 ? (
          <div className="empty-state">No locations yet.</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Location</th>
                  <th scope="col">Type</th>
                  <th scope="col">Path</th>
                  <th scope="col">Area (sq ft)</th>
                  {canManage && <th scope="col" aria-label="Actions" />}
                </tr>
              </thead>
              <tbody>
                {locations.data?.map((location) => (
                  <LocationRow
                    key={location.id}
                    siteId={id}
                    location={location}
                    canManage={canManage}
                    onSaved={() => locations.reload()}
                  />
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {canManage && <CreateLocationCard siteId={id} locations={locations.data ?? []} onSaved={() => locations.reload()} />}
    </div>
  )
}

function EditSiteCard({ site, onSaved }: { site: Site; onSaved: (site: Site) => void }) {
  const [form, setForm] = useState<SiteFormState>(toForm(site))
  const [isActive, setIsActive] = useState(site.isActive)
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    setForm(toForm(site))
    setIsActive(site.isActive)
  }, [site])

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      const saved = await sitesApi.update(site.id, { ...toSiteFields(form), isActive })
      onSaved(saved)
      setNotice('Site saved.')
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The site could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2 className="card__title">Details</h2>
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save the site" />}
      <form onSubmit={handleSubmit} noValidate>
        <SiteFieldInputs form={form} setForm={setForm} error={error} />
        <CheckboxField
          label="Active"
          hint="An inactive site keeps its assets and history but cannot receive new ones."
          checked={isActive}
          onChange={setIsActive}
        />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Save site
        </SubmitButton>
      </form>
    </section>
  )
}

function LocationRow({
  siteId,
  location,
  canManage,
  onSaved,
}: {
  siteId: string
  location: Location
  canManage: boolean
  onSaved: () => void
}) {
  const [editing, setEditing] = useState(false)
  const [form, setForm] = useState({
    type: location.type,
    name: location.name,
    grossAreaSqFt: location.grossAreaSqFt != null ? String(location.grossAreaSqFt) : '',
    isActive: location.isActive,
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await sitesApi.updateLocation(siteId, location.id, {
        type: form.type,
        name: form.name.trim(),
        grossAreaSqFt: numberOrNull(form.grossAreaSqFt),
        isActive: form.isActive,
      })
      setEditing(false)
      onSaved()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The location could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  if (editing) {
    return (
      <tr>
        <td colSpan={5}>
          <form className="inline-form" onSubmit={handleSubmit} noValidate>
            <p className="mono small">{location.path}</p>
            {error && <ErrorState error={error} title="Could not save the location" />}
            <div className="form-grid">
              <Field label="Name" value={form.name} maxLength={200} onChange={(e) => setForm({ ...form, name: e.target.value })} />
              <SelectField label="Type" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as LocationType })}>
                {LOCATION_TYPES.map((t) => (
                  <option key={t} value={t}>
                    {t}
                  </option>
                ))}
              </SelectField>
              <Field
                label="Area (sq ft)"
                type="number"
                min="0"
                value={form.grossAreaSqFt}
                onChange={(e) => setForm({ ...form, grossAreaSqFt: e.target.value })}
              />
            </div>
            <CheckboxField label="Active" checked={form.isActive} onChange={(isActive) => setForm({ ...form, isActive })} />
            <div className="button-row">
              <SubmitButton busy={busy} busyLabel="Saving…">
                Save
              </SubmitButton>
              <button type="button" className="button button--ghost" onClick={() => setEditing(false)}>
                Cancel
              </button>
            </div>
          </form>
        </td>
      </tr>
    )
  }

  return (
    <tr className={location.isActive ? undefined : 'row--inactive'}>
      <td style={{ paddingLeft: `${12 + location.depth * 20}px` }}>
        {location.name} {!location.isActive && <Badge>Inactive</Badge>}
      </td>
      <td>{location.type}</td>
      <td className="mono small">{location.path}</td>
      <td>{location.grossAreaSqFt?.toLocaleString() ?? '—'}</td>
      {canManage && (
        <td className="table__actions">
          <button type="button" className="link-button" onClick={() => setEditing(true)}>
            Edit
          </button>
        </td>
      )}
    </tr>
  )
}

function CreateLocationCard({ siteId, locations, onSaved }: { siteId: string; locations: Location[]; onSaved: () => void }) {
  const [form, setForm] = useState({ parentLocationId: '', type: 'Building' as LocationType, code: '', name: '', grossAreaSqFt: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await sitesApi.createLocation(siteId, {
        parentLocationId: form.parentLocationId || null,
        type: form.type,
        code: form.code.trim(),
        name: form.name.trim(),
        grossAreaSqFt: numberOrNull(form.grossAreaSqFt),
      })
      setForm({ ...form, code: '', name: '', grossAreaSqFt: '' })
      onSaved()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The location could not be added.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2 className="card__title">Add a location</h2>
      {error && <ErrorState error={error} title="Could not add the location" />}
      <form onSubmit={handleSubmit} noValidate>
        <div className="form-grid">
          <SelectField label="Inside" value={form.parentLocationId} onChange={(e) => setForm({ ...form, parentLocationId: e.target.value })}>
            <option value="">The site itself</option>
            {locations
              .filter((l) => l.isActive)
              .map((l) => (
                <option key={l.id} value={l.id}>
                  {'  '.repeat(l.depth)}
                  {l.code} — {l.name}
                </option>
              ))}
          </SelectField>
          <SelectField label="Type" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as LocationType })}>
            {LOCATION_TYPES.map((t) => (
              <option key={t} value={t}>
                {t}
              </option>
            ))}
          </SelectField>
          <Field
            label="Code *"
            value={form.code}
            maxLength={64}
            hint="Unique within the site, e.g. B1-02-214."
            onChange={(e) => setForm({ ...form, code: e.target.value })}
            error={error?.fieldError('code')}
          />
          <Field
            label="Name *"
            value={form.name}
            maxLength={200}
            onChange={(e) => setForm({ ...form, name: e.target.value })}
            error={error?.fieldError('name')}
          />
          <Field
            label="Area (sq ft)"
            type="number"
            min="0"
            value={form.grossAreaSqFt}
            onChange={(e) => setForm({ ...form, grossAreaSqFt: e.target.value })}
          />
        </div>
        <SubmitButton busy={busy} busyLabel="Adding…">
          Add location
        </SubmitButton>
      </form>
    </section>
  )
}
