import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import type { SiteFields } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Field, SubmitButton } from '@/components/Form'
import { Badge, ErrorState, LoadingState, PageHeader, blankToNull, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

export function SitesPage() {
  const { hasPermission } = useAuth()
  const sites = useResource(() => sitesApi.list(), [])
  const [creating, setCreating] = useState(false)

  return (
    <div className="stack">
      <PageHeader
        title="Sites"
        subtitle="Each site is an access boundary: users see the assets of the sites they are assigned to."
        actions={
          hasPermission(Permissions.sites.manage) && !creating ? (
            <button type="button" className="button button--primary" onClick={() => setCreating(true)}>
              Add site
            </button>
          ) : undefined
        }
      />

      {creating && <CreateSiteCard onCancel={() => setCreating(false)} />}

      <section className="card card--flush">
        {sites.loading && !sites.data ? (
          <LoadingState />
        ) : sites.error ? (
          <div className="card__body">
            <ErrorState error={sites.error} />
          </div>
        ) : sites.data?.length === 0 ? (
          <div className="empty-state">No sites yet.</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Code</th>
                  <th scope="col">Name</th>
                  <th scope="col">City</th>
                  <th scope="col">Time zone</th>
                  <th scope="col">Status</th>
                </tr>
              </thead>
              <tbody>
                {sites.data?.map((site) => (
                  <tr key={site.id} className={site.isActive ? undefined : 'row--inactive'}>
                    <td>
                      <Link className="mono" to={`/admin/sites/${site.id}`}>
                        {site.code}
                      </Link>
                    </td>
                    <td>{site.name}</td>
                    <td>{[site.city, site.country].filter(Boolean).join(', ') || '—'}</td>
                    <td>{site.timezoneId}</td>
                    <td>{site.isActive ? <Badge tone="success">Active</Badge> : <Badge>Inactive</Badge>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}

export interface SiteFormState {
  name: string
  addressLine1: string
  addressLine2: string
  city: string
  state: string
  postalCode: string
  country: string
  timezoneId: string
  grossAreaSqFt: string
}

export const EMPTY_SITE: SiteFormState = {
  name: '',
  addressLine1: '',
  addressLine2: '',
  city: '',
  state: '',
  postalCode: '',
  country: '',
  timezoneId: Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC',
  grossAreaSqFt: '',
}

export function toSiteFields(form: SiteFormState): SiteFields {
  return {
    name: form.name.trim(),
    addressLine1: blankToNull(form.addressLine1),
    addressLine2: blankToNull(form.addressLine2),
    city: blankToNull(form.city),
    state: blankToNull(form.state),
    postalCode: blankToNull(form.postalCode),
    country: blankToNull(form.country),
    timezoneId: form.timezoneId.trim(),
    grossAreaSqFt: numberOrNull(form.grossAreaSqFt),
  }
}

/** The fields shared by the create and edit forms. */
export function SiteFieldInputs({
  form,
  setForm,
  error,
}: {
  form: SiteFormState
  setForm: (form: SiteFormState) => void
  error: ApiError | null
}) {
  const bind = (field: keyof SiteFormState) => ({
    value: form[field],
    onChange: (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value }),
    error: error?.fieldError(field),
  })

  return (
    <div className="form-grid">
      <Field label="Name *" maxLength={200} {...bind('name')} />
      <Field label="Time zone *" maxLength={64} hint="IANA name, e.g. America/Phoenix." {...bind('timezoneId')} />
      <Field label="Address line 1" maxLength={200} {...bind('addressLine1')} />
      <Field label="Address line 2" maxLength={200} {...bind('addressLine2')} />
      <Field label="City" maxLength={100} {...bind('city')} />
      <Field label="State or region" maxLength={100} {...bind('state')} />
      <Field label="Postal code" maxLength={20} {...bind('postalCode')} />
      <Field label="Country" maxLength={100} {...bind('country')} />
      <Field label="Gross area (sq ft)" type="number" min="0" {...bind('grossAreaSqFt')} />
    </div>
  )
}

function CreateSiteCard({ onCancel }: { onCancel: () => void }) {
  const navigate = useNavigate()
  const [code, setCode] = useState('')
  const [form, setForm] = useState<SiteFormState>(EMPTY_SITE)
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await sitesApi.create({ ...toSiteFields(form), code: code.trim() })
      navigate(`/admin/sites/${created.id}`)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The site could not be created.'))
      setBusy(false)
    }
  }

  return (
    <section className="card card--accent">
      <h2 className="card__title">Add a site</h2>
      {error && <ErrorState error={error} title="Could not add the site" />}
      <form onSubmit={handleSubmit} noValidate>
        <Field
          label="Code *"
          value={code}
          maxLength={32}
          onChange={(e) => setCode(e.target.value)}
          hint="Short and permanent, e.g. PHX-01. Printed asset tags often quote it."
          error={error?.fieldError('code')}
        />
        <SiteFieldInputs form={form} setForm={setForm} error={error} />
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Adding…">
            Add site
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  )
}
