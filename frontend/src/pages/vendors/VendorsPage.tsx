import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '@/api/errors'
import { VENDOR_STATUSES } from '@/api/types'
import type { VendorSearchQuery, VendorStatus } from '@/api/types'
import { vendorsApi } from '@/api/vendors'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { InsuranceBadge, VendorStatusBadge } from '@/components/AssetBadges'
import { Field, SubmitButton } from '@/components/Form'
import { CheckboxField, ErrorState, LoadingState, PageHeader, Pagination, SelectField, formatDate } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

export function VendorsPage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')
  const [creating, setCreating] = useState(false)

  const query: VendorSearchQuery = {
    search: params.get('search') ?? undefined,
    status: (params.get('status') as VendorStatus | null) ?? undefined,
    insuranceExpiringWithinDays: params.get('expiring') === 'true' ? 30 : undefined,
    sortBy: (params.get('sortBy') as VendorSearchQuery['sortBy'] | null) ?? undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }

  const vendors = useResource((signal) => vendorsApi.search(query, signal), [params.toString()])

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
        title="Vendors"
        subtitle="Contractors, their contracts and how they are performing. Only active vendors with insurance in date can be given work."
        actions={
          hasPermission(Permissions.vendors.create) &&
          !creating && (
            <button type="button" className="button button--primary" onClick={() => setCreating(true)}>
              Onboard vendor
            </button>
          )
        }
      />

      {creating && <CreateVendorCard onCancel={() => setCreating(false)} />}

      <section className="card">
        <form className="filter-bar" onSubmit={handleSearch} role="search">
          <Field label="Search" placeholder="Code, name or trade" value={searchText} onChange={(e) => setSearchText(e.target.value)} />
          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Any status</option>
            {VENDOR_STATUSES.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </SelectField>
          <SelectField label="Sort by" value={query.sortBy ?? 'name'} onChange={(e) => setFilter('sortBy', e.target.value)}>
            <option value="name">Name</option>
            <option value="code">Code</option>
            <option value="insuranceExpiresOn">Insurance expiry</option>
          </SelectField>
          <div className="filter-bar__toggles">
            <CheckboxField
              label="Insurance missing or expiring in 30 days"
              checked={params.get('expiring') === 'true'}
              onChange={(c) => setFilter('expiring', c ? 'true' : undefined)}
            />
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {vendors.error ? (
          <div className="card__body">
            <ErrorState error={vendors.error} title="Could not load vendors" />
          </div>
        ) : vendors.loading && !vendors.data ? (
          <LoadingState />
        ) : vendors.data?.items.length === 0 ? (
          <div className="empty-state">No vendors match these filters.</div>
        ) : (
          vendors.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Vendor</th>
                      <th scope="col">Trade</th>
                      <th scope="col">Status</th>
                      <th scope="col">Insurance</th>
                      <th scope="col">Contracts</th>
                      <th scope="col">Open work</th>
                      <th scope="col">Latest score</th>
                    </tr>
                  </thead>
                  <tbody>
                    {vendors.data.items.map((v) => (
                      <tr key={v.id}>
                        <td>
                          <Link to={`/vendors/${v.id}`}>{v.name}</Link>
                          <div className="muted small mono">{v.code}</div>
                        </td>
                        <td>{v.trade ?? '—'}</td>
                        <td>
                          <VendorStatusBadge status={v.status} />
                        </td>
                        <td>
                          <InsuranceBadge standing={v.insurance} />
                          {v.insuranceExpiresOn && <div className="muted small">{formatDate(v.insuranceExpiresOn)}</div>}
                        </td>
                        <td>{v.activeContracts}</td>
                        <td>{v.openWorkOrders}</td>
                        <td>{v.latestOverallScore != null ? `${v.latestOverallScore.toFixed(1)} / 5` : '—'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={vendors.data.page}
                  totalPages={vendors.data.totalPages}
                  totalCount={vendors.data.totalCount}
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

function CreateVendorCard({ onCancel }: { onCancel: () => void }) {
  const navigate = useNavigate()
  const [form, setForm] = useState({ code: '', name: '', trade: '', email: '', phone: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await vendorsApi.create({
        code: form.code.trim(),
        name: form.name.trim(),
        trade: form.trade.trim() || null,
        email: form.email.trim() || null,
        phone: form.phone.trim() || null,
      })
      navigate(`/vendors/${created.id}`)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The vendor could not be created.'))
      setBusy(false)
    }
  }

  const bind = (field: keyof typeof form) => ({
    value: form[field],
    onChange: (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value }),
    error: error?.fieldError(field),
  })

  return (
    <section className="card card--accent">
      <h2 className="card__title">Onboard a vendor</h2>
      <p className="muted">New vendors start as prospective. Activate them, with insurance on record, before assigning work.</p>
      {error && <ErrorState error={error} title="Could not create the vendor" />}
      <form onSubmit={handleSubmit} noValidate>
        <div className="form-grid">
          <Field label="Code *" maxLength={32} hint="Short and permanent, e.g. ARCTIC." {...bind('code')} />
          <Field label="Name *" maxLength={200} {...bind('name')} />
          <Field label="Trade" maxLength={100} placeholder="HVAC, Electrical, Lifts…" {...bind('trade')} />
          <Field label="Email" type="email" maxLength={256} {...bind('email')} />
          <Field label="Phone" maxLength={32} {...bind('phone')} />
        </div>
        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Creating…">
            Create vendor
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Cancel
          </button>
        </div>
      </form>
    </section>
  )
}
