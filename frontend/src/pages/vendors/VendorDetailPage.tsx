import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { usersApi } from '@/api/admin'
import { sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { VENDOR_STATUSES, WORK_ORDER_PRIORITIES } from '@/api/types'
import type { Contract, ServiceLevel, VendorContact, VendorDetail, VendorStatus, WorkOrderPriority } from '@/api/types'
import { vendorsApi } from '@/api/vendors'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { ContractStatusBadge, InsuranceBadge, VendorStatusBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import {
  Badge,
  CheckboxField,
  ErrorState,
  LoadingState,
  PageHeader,
  SelectField,
  TextAreaField,
  blankToNull,
  formatDate,
  formatDateTime,
  numberOrNull,
} from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

function minutes(m: number): string {
  if (m % 1440 === 0) return `${m / 1440} d`
  if (m % 60 === 0) return `${m / 60} h`
  return `${m} min`
}

function useSave() {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setError(null)
    try {
      await action()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'That could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return { busy, error, run }
}

export function VendorDetailPage() {
  const { id = '' } = useParams()
  const { hasPermission } = useAuth()
  const vendor = useResource(() => vendorsApi.get(id), [id])
  const performance = useResource(() => vendorsApi.performance(id), [id])

  if (vendor.loading && !vendor.data) return <LoadingState />
  if (vendor.error || !vendor.data) return <ErrorState error={vendor.error} title="Could not load this vendor" />

  const v = vendor.data
  const p = performance.data

  return (
    <div className="stack">
      <p className="small">
        <Link to="/vendors">← Vendors</Link>
      </p>

      <PageHeader
        title={v.name}
        subtitle={
          <span className="badge-row">
            <span className="mono">{v.code}</span>
            <VendorStatusBadge status={v.status} />
            <InsuranceBadge standing={v.insurance} />
            {v.trade && <span>{v.trade}</span>}
          </span>
        }
      />

      {!v.canTakeWork && (
        <Alert tone="info" title="Cannot be given work">
          <p>{v.cannotTakeWorkReason}</p>
        </Alert>
      )}

      <section className="card">
        <h2 className="card__title">Performance, last 90 days</h2>
        <p className="muted small">Computed from work orders assigned to this vendor.</p>
        {p ? (
          <dl className="detail-grid">
            <div>
              <dt>Assigned</dt>
              <dd>{p.workOrdersAssigned}</dd>
            </div>
            <div>
              <dt>Completed</dt>
              <dd>{p.workOrdersCompleted}</dd>
            </div>
            <div>
              <dt>On time</dt>
              <dd>{p.onTimePercent != null ? `${p.onTimePercent}%` : '—'}</dd>
            </div>
            <div>
              <dt>Average response</dt>
              <dd>{p.averageResponseMinutes != null ? minutes(p.averageResponseMinutes) : '—'}</dd>
            </div>
            <div>
              <dt>Average resolution</dt>
              <dd>{p.averageResolutionMinutes != null ? minutes(p.averageResolutionMinutes) : '—'}</dd>
            </div>
            <div>
              <dt>Open now</dt>
              <dd>{p.openWorkOrders}</dd>
            </div>
          </dl>
        ) : (
          <LoadingState />
        )}
      </section>

      {hasPermission(Permissions.vendors.update) ? (
        <DetailsCard vendor={v} onSaved={vendor.setData} />
      ) : (
        <section className="card">
          <dl className="detail-grid">
            <div>
              <dt>Email</dt>
              <dd>{v.email ?? '—'}</dd>
            </div>
            <div>
              <dt>Phone</dt>
              <dd>{v.phone ?? '—'}</dd>
            </div>
            <div>
              <dt>Insurance until</dt>
              <dd>{formatDate(v.insuranceExpiresOn)}</dd>
            </div>
          </dl>
        </section>
      )}

      <ContactsCard vendor={v} canEdit={hasPermission(Permissions.vendors.update)} onSaved={vendor.setData} />

      <ContractsCard vendor={v} canManage={hasPermission(Permissions.vendors.manageContracts)} onChanged={() => vendor.reload()} />

      <EvaluationsCard
        vendor={v}
        canEvaluate={hasPermission(Permissions.vendors.evaluate)}
        onSaved={() => {
          vendor.reload()
          performance.reload()
        }}
      />
    </div>
  )
}

function DetailsCard({ vendor, onSaved }: { vendor: VendorDetail; onSaved: (v: VendorDetail) => void }) {
  const toForm = (v: VendorDetail) => ({
    name: v.name,
    trade: v.trade ?? '',
    status: v.status,
    email: v.email ?? '',
    phone: v.phone ?? '',
    website: v.website ?? '',
    addressLine1: v.addressLine1 ?? '',
    city: v.city ?? '',
    country: v.country ?? '',
    taxNumber: v.taxNumber ?? '',
    insuranceProvider: v.insuranceProvider ?? '',
    insurancePolicyNumber: v.insurancePolicyNumber ?? '',
    insuranceExpiresOn: v.insuranceExpiresOn ?? '',
    notes: v.notes ?? '',
  })
  const [form, setForm] = useState(toForm(vendor))
  const [notice, setNotice] = useState<string | null>(null)
  const { busy, error, run } = useSave()
  useEffect(() => setForm(toForm(vendor)), [vendor])

  const bind = (field: Exclude<keyof typeof form, 'status'>) => ({
    value: form[field],
    onChange: (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value }),
    error: error?.fieldError(field),
  })

  function submit(event: FormEvent) {
    event.preventDefault()
    setNotice(null)
    void run(async () => {
      onSaved(
        await vendorsApi.update(vendor.id, {
          name: form.name.trim(),
          trade: blankToNull(form.trade),
          status: form.status,
          email: blankToNull(form.email),
          phone: blankToNull(form.phone),
          website: blankToNull(form.website),
          addressLine1: blankToNull(form.addressLine1),
          city: blankToNull(form.city),
          country: blankToNull(form.country),
          taxNumber: blankToNull(form.taxNumber),
          insuranceProvider: blankToNull(form.insuranceProvider),
          insurancePolicyNumber: blankToNull(form.insurancePolicyNumber),
          insuranceExpiresOn: form.insuranceExpiresOn || null,
          notes: blankToNull(form.notes),
        }),
      )
      setNotice('Vendor saved.')
    })
  }

  return (
    <section className="card">
      <h2 className="card__title">Details</h2>
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save the vendor" />}
      <form onSubmit={submit} noValidate>
        <div className="form-grid">
          <Field label="Name *" maxLength={200} {...bind('name')} />
          <SelectField label="Status" value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value as VendorStatus })}>
            {VENDOR_STATUSES.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </SelectField>
          <Field label="Trade" maxLength={100} {...bind('trade')} />
          <Field label="Email" type="email" maxLength={256} {...bind('email')} />
          <Field label="Phone" maxLength={32} {...bind('phone')} />
          <Field label="Website" type="url" maxLength={256} {...bind('website')} />
          <Field label="Address" maxLength={200} {...bind('addressLine1')} />
          <Field label="City" maxLength={100} {...bind('city')} />
          <Field label="Country" maxLength={100} {...bind('country')} />
          <Field label="Tax number" maxLength={64} {...bind('taxNumber')} />
        </div>
        <h3 className="section-label">Insurance</h3>
        <div className="form-grid">
          <Field label="Provider" maxLength={200} {...bind('insuranceProvider')} />
          <Field label="Policy number" maxLength={100} {...bind('insurancePolicyNumber')} />
          <Field label="Expires on" type="date" hint="No date means no cover on record, which blocks assignment." {...bind('insuranceExpiresOn')} />
        </div>
        <TextAreaField label="Notes" maxLength={4000} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Save vendor
        </SubmitButton>
      </form>
    </section>
  )
}

const EMPTY_CONTACT = { name: '', email: '', phone: '', jobTitle: '', isPrimary: false, userId: '' }

function ContactsCard({ vendor, canEdit, onSaved }: { vendor: VendorDetail; canEdit: boolean; onSaved: (v: VendorDetail) => void }) {
  const { hasPermission } = useAuth()
  const canListUsers = canEdit && hasPermission(Permissions.users.read)
  const accounts = useResource(
    () => (canListUsers ? usersApi.search({ role: 'Vendor User', pageSize: 200 }) : Promise.resolve(null)),
    [canListUsers],
  )
  const [editing, setEditing] = useState<VendorContact | 'new' | null>(null)
  const [form, setForm] = useState(EMPTY_CONTACT)
  const { busy, error, run } = useSave()

  function open(contact: VendorContact | 'new') {
    setEditing(contact)
    setForm(
      contact === 'new'
        ? EMPTY_CONTACT
        : {
            name: contact.name,
            email: contact.email ?? '',
            phone: contact.phone ?? '',
            jobTitle: contact.jobTitle ?? '',
            isPrimary: contact.isPrimary,
            userId: contact.userId ?? '',
          },
    )
  }

  function submit(event: FormEvent) {
    event.preventDefault()
    const body = {
      name: form.name.trim(),
      email: blankToNull(form.email),
      phone: blankToNull(form.phone),
      jobTitle: blankToNull(form.jobTitle),
      isPrimary: form.isPrimary,
      userId: form.userId || null,
    }
    void run(async () => {
      onSaved(editing === 'new' || editing === null ? await vendorsApi.addContact(vendor.id, body) : await vendorsApi.updateContact(vendor.id, editing.id, body))
      setEditing(null)
    })
  }

  function remove(contact: VendorContact) {
    if (!window.confirm(`Remove ${contact.name}? A linked account loses access to this vendor's work.`)) return
    void run(async () => onSaved(await vendorsApi.removeContact(vendor.id, contact.id)))
  }

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">Contacts</h2>
        {canEdit && editing === null && (
          <button type="button" className="button button--ghost" onClick={() => open('new')}>
            Add contact
          </button>
        )}
      </div>
      <p className="muted small">A contact linked to a Vendor User account can sign in and work this vendor's jobs — and only this vendor's.</p>
      {error && <ErrorState error={error} title="Could not save the contact" />}

      {editing !== null && (
        <form onSubmit={submit} className="inline-form" noValidate>
          <div className="form-grid">
            <Field label="Name *" maxLength={200} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={error?.fieldError('name')} />
            <Field label="Job title" maxLength={150} value={form.jobTitle} onChange={(e) => setForm({ ...form, jobTitle: e.target.value })} />
            <Field label="Email" type="email" maxLength={256} value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
            <Field label="Phone" maxLength={32} value={form.phone} onChange={(e) => setForm({ ...form, phone: e.target.value })} />
            {canListUsers && (
              <SelectField label="Sign-in account" value={form.userId} onChange={(e) => setForm({ ...form, userId: e.target.value })} error={error?.fieldError('userId')}>
                <option value="">None</option>
                {accounts.data?.items.map((u) => (
                  <option key={u.id} value={u.id}>
                    {u.fullName} — {u.email}
                  </option>
                ))}
              </SelectField>
            )}
          </div>
          <CheckboxField label="Primary contact" checked={form.isPrimary} onChange={(isPrimary) => setForm({ ...form, isPrimary })} />
          <div className="button-row">
            <SubmitButton busy={busy} busyLabel="Saving…">
              Save contact
            </SubmitButton>
            <button type="button" className="button button--ghost" onClick={() => setEditing(null)}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {vendor.contacts.length === 0 ? (
        <p className="muted">No contacts yet.</p>
      ) : (
        <ul className="plain-list">
          {vendor.contacts.map((c) => (
            <li key={c.id}>
              <strong>{c.name}</strong> {c.isPrimary && <Badge tone="info">Primary</Badge>} {c.userEmail && <Badge tone="success">Signs in as {c.userEmail}</Badge>}
              <div className="muted small">{[c.jobTitle, c.email, c.phone].filter(Boolean).join(' · ')}</div>
              {canEdit && (
                <div className="small">
                  <button type="button" className="link-button" onClick={() => open(c)}>
                    Edit
                  </button>{' '}
                  ·{' '}
                  <button type="button" className="link-button" onClick={() => remove(c)}>
                    Remove
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

function ContractsCard({ vendor, canManage, onChanged }: { vendor: VendorDetail; canManage: boolean; onChanged: () => void }) {
  const [editing, setEditing] = useState<Contract | 'new' | null>(null)

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">Contracts</h2>
        {canManage && editing === null && (
          <button type="button" className="button button--ghost" onClick={() => setEditing('new')}>
            New contract
          </button>
        )}
      </div>

      {editing !== null && (
        <ContractForm
          vendor={vendor}
          contract={editing === 'new' ? null : editing}
          onCancel={() => setEditing(null)}
          onSaved={() => {
            setEditing(null)
            onChanged()
          }}
        />
      )}

      {vendor.contracts.length === 0 ? (
        <p className="muted">No contracts yet.</p>
      ) : (
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Contract</th>
                <th scope="col">Covers</th>
                <th scope="col">Term</th>
                <th scope="col">Value</th>
                <th scope="col">Service levels</th>
                <th scope="col">Status</th>
                {canManage && <th scope="col" aria-label="Actions" />}
              </tr>
            </thead>
            <tbody>
              {vendor.contracts.map((c) => (
                <tr key={c.id}>
                  <td>
                    {c.title}
                    <div className="muted small mono">{c.reference}</div>
                  </td>
                  <td>{c.siteCode ?? 'All sites'}</td>
                  <td>
                    {formatDate(c.startsOn)} – {formatDate(c.endsOn)}
                  </td>
                  <td>{c.value != null ? `${c.value.toLocaleString()} ${c.currencyCode ?? ''}` : '—'}</td>
                  <td className="small">
                    {c.serviceLevels.length === 0
                      ? '—'
                      : c.serviceLevels.map((s) => (
                          <div key={s.priority}>
                            {s.priority}: respond {minutes(s.responseMinutes)}, resolve {minutes(s.resolutionMinutes)}
                          </div>
                        ))}
                  </td>
                  <td>
                    <ContractStatusBadge status={c.status} /> {c.renewalDue && <Badge tone="warning">Renewal due</Badge>}
                    {c.terminationReason && <div className="muted small">{c.terminationReason}</div>}
                  </td>
                  {canManage && (
                    <td className="table__actions">
                      {c.status !== 'Terminated' && (
                        <button type="button" className="link-button" onClick={() => setEditing(c)}>
                          Edit
                        </button>
                      )}
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function ContractForm({
  vendor,
  contract,
  onCancel,
  onSaved,
}: {
  vendor: VendorDetail
  contract: Contract | null
  onCancel: () => void
  onSaved: () => void
}) {
  const sites = useResource(() => sitesApi.accessible(), [])
  const [form, setForm] = useState({
    reference: contract?.reference ?? '',
    title: contract?.title ?? '',
    scope: contract?.scope ?? '',
    siteId: contract?.siteId ?? '',
    startsOn: contract?.startsOn ?? '',
    endsOn: contract?.endsOn ?? '',
    renewalNoticeDays: String(contract?.renewalNoticeDays ?? 60),
    value: contract?.value != null ? String(contract.value) : '',
    currencyCode: contract?.currencyCode ?? '',
  })
  const [levels, setLevels] = useState<Record<WorkOrderPriority, { response: string; resolution: string }>>(() => {
    const initial = Object.fromEntries(WORK_ORDER_PRIORITIES.map((p) => [p, { response: '', resolution: '' }])) as Record<
      WorkOrderPriority,
      { response: string; resolution: string }
    >
    for (const s of contract?.serviceLevels ?? []) {
      initial[s.priority] = { response: String(s.responseMinutes / 60), resolution: String(s.resolutionMinutes / 60) }
    }
    return initial
  })
  const [terminateReason, setTerminateReason] = useState('')
  const { busy, error, run } = useSave()

  const set = (field: keyof typeof form) => (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value })

  function submit(event: FormEvent) {
    event.preventDefault()
    const serviceLevels: ServiceLevel[] = WORK_ORDER_PRIORITIES.flatMap((p) => {
      const response = numberOrNull(levels[p].response)
      const resolution = numberOrNull(levels[p].resolution)
      return response && resolution ? [{ priority: p, responseMinutes: Math.round(response * 60), resolutionMinutes: Math.round(resolution * 60) }] : []
    })
    const body = {
      title: form.title.trim(),
      scope: blankToNull(form.scope),
      siteId: form.siteId || null,
      startsOn: form.startsOn,
      endsOn: form.endsOn,
      renewalNoticeDays: numberOrNull(form.renewalNoticeDays) ?? 0,
      value: numberOrNull(form.value),
      currencyCode: blankToNull(form.currencyCode),
      serviceLevels,
    }
    void run(async () => {
      if (contract) await vendorsApi.updateContract(contract.id, body)
      else await vendorsApi.createContract(vendor.id, { ...body, reference: form.reference.trim() })
      onSaved()
    })
  }

  function terminate() {
    if (!contract || !terminateReason.trim()) return
    void run(async () => {
      await vendorsApi.terminateContract(contract.id, terminateReason.trim())
      onSaved()
    })
  }

  return (
    <div className="inline-form">
      {error && <ErrorState error={error} title="Could not save the contract" />}
      <form onSubmit={submit} noValidate>
        <div className="form-grid">
          {!contract && <Field label="Reference *" maxLength={64} value={form.reference} onChange={set('reference')} error={error?.fieldError('reference')} />}
          <Field label="Title *" maxLength={200} value={form.title} onChange={set('title')} error={error?.fieldError('title')} />
          <SelectField label="Covers" value={form.siteId} onChange={set('siteId')}>
            <option value="">All sites</option>
            {sites.data?.map((s) => (
              <option key={s.id} value={s.id}>
                {s.code} — {s.name}
              </option>
            ))}
          </SelectField>
          <Field label="Starts *" type="date" value={form.startsOn} onChange={set('startsOn')} />
          <Field label="Ends *" type="date" value={form.endsOn} onChange={set('endsOn')} error={error?.fieldError('endsOn')} />
          <Field label="Renewal notice (days)" type="number" min="0" max="365" value={form.renewalNoticeDays} onChange={set('renewalNoticeDays')} />
          <Field label="Value" type="number" min="0" step="0.01" value={form.value} onChange={set('value')} />
          <Field label="Currency" maxLength={3} placeholder="USD" value={form.currencyCode} onChange={set('currencyCode')} error={error?.fieldError('currencyCode')} />
        </div>
        <TextAreaField label="Scope" maxLength={4000} value={form.scope} onChange={set('scope')} />

        <h3 className="section-label">Service levels (hours)</h3>
        <p className="muted small">Leave a priority blank for no target. A work order assigned under this contract with no due date gets the resolution target as its due date.</p>
        <div className="form-grid">
          {WORK_ORDER_PRIORITIES.map((p) => (
            <div key={p} className="form-grid">
              <Field
                label={`${p}: respond within`}
                type="number"
                min="0"
                step="0.25"
                value={levels[p].response}
                onChange={(e) => setLevels({ ...levels, [p]: { ...levels[p], response: e.target.value } })}
              />
              <Field
                label="resolve within"
                type="number"
                min="0"
                step="0.25"
                value={levels[p].resolution}
                onChange={(e) => setLevels({ ...levels, [p]: { ...levels[p], resolution: e.target.value } })}
              />
            </div>
          ))}
        </div>
        {error?.fieldError('serviceLevels') && <p className="field__error">{error.fieldError('serviceLevels')}</p>}

        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Saving…">
            {contract ? 'Save contract' : 'Create contract'}
          </SubmitButton>
          <button type="button" className="button button--ghost" onClick={onCancel}>
            Cancel
          </button>
        </div>
      </form>

      {contract && (
        <div className="card card--danger" style={{ marginTop: 'var(--space-4)' }}>
          <h3 className="card__title">Terminate</h3>
          <div className="form-narrow">
            <Field label="Reason *" maxLength={400} value={terminateReason} onChange={(e) => setTerminateReason(e.target.value)} />
            <button type="button" className="button button--danger" onClick={terminate} disabled={busy || !terminateReason.trim()}>
              Terminate contract
            </button>
          </div>
        </div>
      )}
    </div>
  )
}

function EvaluationsCard({ vendor, canEvaluate, onSaved }: { vendor: VendorDetail; canEvaluate: boolean; onSaved: () => void }) {
  const today = new Date().toISOString().slice(0, 10)
  const ninetyDaysAgo = new Date(Date.now() - 90 * 86_400_000).toISOString().slice(0, 10)
  const [open, setOpen] = useState(false)
  const [form, setForm] = useState({ periodStart: ninetyDaysAgo, periodEnd: today, quality: '3', timeliness: '3', cost: '3', safety: '3', comments: '' })
  const { busy, error, run } = useSave()

  function submit(event: FormEvent) {
    event.preventDefault()
    void run(async () => {
      await vendorsApi.evaluate(vendor.id, {
        periodStart: form.periodStart,
        periodEnd: form.periodEnd,
        qualityScore: Number(form.quality),
        timelinessScore: Number(form.timeliness),
        costScore: Number(form.cost),
        safetyScore: Number(form.safety),
        comments: blankToNull(form.comments),
      })
      setOpen(false)
      onSaved()
    })
  }

  const score = (field: 'quality' | 'timeliness' | 'cost' | 'safety', label: string) => (
    <SelectField label={label} value={form[field]} onChange={(e) => setForm({ ...form, [field]: e.target.value })}>
      {[1, 2, 3, 4, 5].map((n) => (
        <option key={n} value={n}>
          {n}
        </option>
      ))}
    </SelectField>
  )

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">Evaluations</h2>
        {canEvaluate && !open && (
          <button type="button" className="button button--ghost" onClick={() => setOpen(true)}>
            Evaluate
          </button>
        )}
      </div>

      {open && (
        <form onSubmit={submit} className="inline-form" noValidate>
          {error && <ErrorState error={error} title="Could not record the evaluation" />}
          <p className="muted small">Scores are 1 (poor) to 5 (excellent). The work-order figures for the period are added automatically.</p>
          <div className="form-grid">
            <Field label="From" type="date" value={form.periodStart} onChange={(e) => setForm({ ...form, periodStart: e.target.value })} />
            <Field label="To" type="date" value={form.periodEnd} onChange={(e) => setForm({ ...form, periodEnd: e.target.value })} error={error?.fieldError('periodEnd')} />
            {score('quality', 'Quality')}
            {score('timeliness', 'Timeliness')}
            {score('cost', 'Cost')}
            {score('safety', 'Safety')}
          </div>
          <TextAreaField label="Comments" maxLength={4000} value={form.comments} onChange={(e) => setForm({ ...form, comments: e.target.value })} />
          <div className="button-row">
            <SubmitButton busy={busy} busyLabel="Saving…">
              Record evaluation
            </SubmitButton>
            <button type="button" className="button button--ghost" onClick={() => setOpen(false)}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {vendor.evaluations.length === 0 ? (
        <p className="muted">Not evaluated yet.</p>
      ) : (
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Period</th>
                <th scope="col">Overall</th>
                <th scope="col">Quality · Time · Cost · Safety</th>
                <th scope="col">Jobs on time</th>
                <th scope="col">By</th>
              </tr>
            </thead>
            <tbody>
              {vendor.evaluations.map((e) => (
                <tr key={e.id}>
                  <td>
                    {formatDate(e.periodStart)} – {formatDate(e.periodEnd)}
                  </td>
                  <td>
                    <strong>{e.overallScore.toFixed(2)}</strong> / 5
                  </td>
                  <td>
                    {e.qualityScore} · {e.timelinessScore} · {e.costScore} · {e.safetyScore}
                  </td>
                  <td>
                    {e.workOrdersOnTime} of {e.workOrdersCompleted}
                  </td>
                  <td className="small">
                    {e.actorEmail}
                    <div className="muted">{formatDateTime(e.evaluatedAtUtc)}</div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
