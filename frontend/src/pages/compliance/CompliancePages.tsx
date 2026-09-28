import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { complianceApi } from '@/api/compliance'
import { ApiError } from '@/api/errors'
import { ATTESTATION_OUTCOMES, COMPLIANCE_STATUSES, RECURRENCE_UNITS } from '@/api/types'
import type { AttestationOutcome, ComplianceCounts, ComplianceStatus, ObligationDetail, RecurrenceUnit } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { ComplianceStatusBadge, OutcomeBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import {
  Badge,
  CheckboxField,
  ErrorState,
  LoadingState,
  PageHeader,
  Pagination,
  SelectField,
  TextAreaField,
  blankToNull,
  formatDate,
  formatDateTime,
  humanize,
} from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

function every(unit: RecurrenceUnit, value: number): string {
  return value === 1 ? `Every ${unit.toLowerCase()}` : `Every ${value} ${unit.toLowerCase()}s`
}

function CountsStrip({ counts }: { counts: ComplianceCounts }) {
  return (
    <dl className="detail-grid">
      <div>
        <dt>Compliance</dt>
        <dd className="stat">{counts.compliancePercent != null ? `${counts.compliancePercent}%` : '—'}</dd>
      </div>
      <div>
        <dt>Compliant</dt>
        <dd>{counts.compliant}</dd>
      </div>
      <div>
        <dt>Due within 30 days</dt>
        <dd>{counts.dueSoon}</dd>
      </div>
      <div>
        <dt>Overdue</dt>
        <dd>{counts.overdue > 0 ? <Badge tone="danger">{counts.overdue}</Badge> : 0}</dd>
      </div>
      <div>
        <dt>Failed last check</dt>
        <dd>{counts.nonCompliant > 0 ? <Badge tone="danger">{counts.nonCompliant}</Badge> : 0}</dd>
      </div>
    </dl>
  )
}

/** The compliance register: what is due, where, and what failed. */
export function CompliancePage() {
  const { hasPermission } = useAuth()
  const [params, setParams] = useSearchParams()
  const [searchText, setSearchText] = useState(params.get('search') ?? '')
  const query = {
    search: params.get('search') ?? undefined,
    status: (params.get('status') as ComplianceStatus | null) ?? undefined,
    siteId: params.get('siteId') ?? undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 25,
  }
  const obligations = useResource((signal) => complianceApi.search(query, signal), [params.toString()])
  const summary = useResource(() => complianceApi.summary(), [])
  const sites = useResource(() => sitesApi.accessible(), [])

  function setFilter(name: string, value: string | undefined) {
    const next = new URLSearchParams(params)
    if (value) next.set(name, value)
    else next.delete(name)
    if (name !== 'page') next.delete('page')
    setParams(next, { replace: name !== 'page' })
  }

  return (
    <div className="stack">
      <PageHeader
        title="Compliance"
        subtitle="Statutory obligations and the evidence they were met. Status comes from the record, not from anyone's say-so."
        actions={
          <>
            {hasPermission(Permissions.audit.read) && (
              <Link className="button button--ghost" to="/compliance/audit-trail">
                Audit trail
              </Link>
            )}
            {hasPermission(Permissions.compliance.manage) && (
              <Link className="button button--primary" to="/compliance/new">
                New obligation
              </Link>
            )}
          </>
        }
      />

      {summary.data && (
        <section className="card">
          <h2 className="card__title">Across your sites</h2>
          <CountsStrip counts={summary.data.overall} />
          {summary.data.sites.length > 1 && (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Site</th>
                    <th scope="col">Compliance</th>
                    <th scope="col">Overdue</th>
                    <th scope="col">Failed</th>
                  </tr>
                </thead>
                <tbody>
                  {summary.data.sites.map((s) => (
                    <tr key={s.siteId}>
                      <td>
                        <button type="button" className="link-button" onClick={() => setFilter('siteId', s.siteId)}>
                          {s.siteCode}
                        </button>{' '}
                        <span className="muted small">{s.siteName}</span>
                      </td>
                      <td>{s.counts.compliancePercent != null ? `${s.counts.compliancePercent}%` : '—'}</td>
                      <td>{s.counts.overdue}</td>
                      <td>{s.counts.nonCompliant}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      <section className="card">
        <form
          className="filter-bar"
          role="search"
          onSubmit={(e) => {
            e.preventDefault()
            setFilter('search', searchText.trim() || undefined)
          }}
        >
          <Field label="Search" placeholder="Code or title" value={searchText} onChange={(e) => setSearchText(e.target.value)} />
          <SelectField label="Site" value={query.siteId ?? ''} onChange={(e) => setFilter('siteId', e.target.value || undefined)}>
            <option value="">All my sites</option>
            {sites.data?.map((s) => (
              <option key={s.id} value={s.id}>
                {s.code} — {s.name}
              </option>
            ))}
          </SelectField>
          <SelectField label="Status" value={query.status ?? ''} onChange={(e) => setFilter('status', e.target.value || undefined)}>
            <option value="">Any status</option>
            {COMPLIANCE_STATUSES.map((s) => (
              <option key={s} value={s}>
                {humanize(s)}
              </option>
            ))}
          </SelectField>
          <div className="filter-bar__toggles">
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {obligations.error ? (
          <div className="card__body">
            <ErrorState error={obligations.error} />
          </div>
        ) : obligations.loading && !obligations.data ? (
          <LoadingState />
        ) : obligations.data?.items.length === 0 ? (
          <div className="empty-state">No obligations match.</div>
        ) : (
          obligations.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Obligation</th>
                      <th scope="col">Regime</th>
                      <th scope="col">Site</th>
                      <th scope="col">Frequency</th>
                      <th scope="col">Next due</th>
                      <th scope="col">Last check</th>
                      <th scope="col">Status</th>
                    </tr>
                  </thead>
                  <tbody>
                    {obligations.data.items.map((o) => (
                      <tr key={o.id}>
                        <td>
                          <Link to={`/compliance/obligations/${o.id}`}>{o.title}</Link>
                          <div className="muted small mono">
                            {o.code}
                            {o.assetTag ? ` · ${o.assetTag}` : ''}
                          </div>
                        </td>
                        <td>{o.regime}</td>
                        <td>{o.siteCode}</td>
                        <td>{every(o.intervalUnit, o.intervalValue)}</td>
                        <td>{formatDate(o.nextDueOn)}</td>
                        <td>{o.lastOutcome ? <OutcomeBadge outcome={o.lastOutcome} /> : <span className="muted">Never</span>}</td>
                        <td>
                          <ComplianceStatusBadge status={o.status} />
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={obligations.data.page}
                  totalPages={obligations.data.totalPages}
                  totalCount={obligations.data.totalCount}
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

/** Create (`/compliance/new`) or view and edit (`/compliance/obligations/:id`) an obligation. */
export function ObligationPage() {
  const { id } = useParams()
  const isNew = !id
  const navigate = useNavigate()
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.compliance.manage)
  const obligation = useResource(() => (id ? complianceApi.get(id) : Promise.resolve(null)), [id])
  const sites = useResource(() => sitesApi.accessible(), [])

  const [form, setForm] = useState({
    code: '',
    siteId: '',
    title: '',
    description: '',
    regime: '',
    reference: '',
    assetId: '',
    intervalUnit: 'Year' as RecurrenceUnit,
    intervalValue: '1',
    nextDueOn: '',
    isActive: true,
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const o = obligation.data
    if (!o) return
    setForm({
      code: o.code,
      siteId: o.siteId,
      title: o.title,
      description: o.description ?? '',
      regime: o.regime,
      reference: o.reference ?? '',
      assetId: o.assetId ?? '',
      intervalUnit: o.intervalUnit,
      intervalValue: String(o.intervalValue),
      nextDueOn: o.nextDueOn,
      isActive: o.isActive,
    })
  }, [obligation.data])

  useEffect(() => {
    if (isNew && !form.siteId && sites.data?.[0]) setForm((f) => ({ ...f, siteId: sites.data![0]!.id }))
  }, [isNew, form.siteId, sites.data])

  const assets = useResource(() => (form.siteId ? assetsApi.search({ siteId: form.siteId, pageSize: 200 }) : Promise.resolve(null)), [form.siteId])
  const set = (field: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [field]: e.target.value }))

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    setNotice(null)
    const fields = {
      title: form.title.trim(),
      description: blankToNull(form.description),
      regime: form.regime.trim(),
      reference: blankToNull(form.reference),
      assetId: form.assetId || null,
      intervalUnit: form.intervalUnit,
      intervalValue: Number(form.intervalValue) || 1,
      nextDueOn: form.nextDueOn,
    }
    try {
      if (isNew) {
        const created = await complianceApi.create({ ...fields, code: form.code.trim(), siteId: form.siteId })
        navigate(`/compliance/obligations/${created.id}`, { replace: true })
      } else if (id) {
        obligation.setData(await complianceApi.update(id, { ...fields, isActive: form.isActive }))
        setNotice('Obligation saved.')
      }
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The obligation could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  if (!isNew && obligation.loading && !obligation.data) return <LoadingState />
  if (!isNew && (obligation.error || !obligation.data)) return <ErrorState error={obligation.error} title="Could not load this obligation" />

  const o = obligation.data

  return (
    <div className="stack">
      <p className="small">
        <Link to="/compliance">← Compliance</Link>
      </p>
      <PageHeader
        title={o ? o.title : 'New obligation'}
        subtitle={
          o && (
            <span className="badge-row">
              <span className="mono">{o.code}</span>
              <ComplianceStatusBadge status={o.status} />
              <span>
                {o.siteName} · next due {formatDate(o.nextDueOn)}
              </span>
            </span>
          )
        }
      />

      {o && o.status === 'NonCompliant' && (
        <Alert tone="error" title="Failed its last check">
          <p>It stays non-compliant until a passing check is recorded.</p>
        </Alert>
      )}

      {o && hasPermission(Permissions.compliance.attest) && <AttestCard obligation={o} onSaved={obligation.setData} />}

      {o && (
        <section className="card">
          <h2 className="card__title">Evidence</h2>
          {o.attestations.length === 0 ? (
            <p className="muted">No checks recorded yet.</p>
          ) : (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Performed</th>
                    <th scope="col">Outcome</th>
                    <th scope="col">Evidence</th>
                    <th scope="col">By</th>
                    <th scope="col">Recorded</th>
                  </tr>
                </thead>
                <tbody>
                  {o.attestations.map((a) => (
                    <tr key={a.id}>
                      <td>{formatDate(a.performedOn)}</td>
                      <td>
                        <OutcomeBadge outcome={a.outcome} />
                        {a.workOrderId && (
                          <div className="small">
                            <Link to={`/maintenance/work-orders/${a.workOrderId}`}>{a.workOrderReference}</Link>
                          </div>
                        )}
                      </td>
                      <td>
                        <span className="mono small">{a.evidenceReference}</span>
                        {a.notes && <div className="muted small">{a.notes}</div>}
                      </td>
                      <td>{a.performedBy ?? '—'}</td>
                      <td className="small">
                        {a.actorEmail}
                        <div className="muted">{formatDateTime(a.attestedAtUtc)}</div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save the obligation" />}

      <form className="card" onSubmit={submit} noValidate>
        <h2 className="card__title">Details</h2>
        <fieldset className="fieldset" disabled={!canManage}>
          <div className="form-grid">
            {isNew && (
              <>
                <Field label="Code *" maxLength={64} value={form.code} onChange={set('code')} error={error?.fieldError('code')} />
                <SelectField label="Site *" value={form.siteId} onChange={(e) => setForm((f) => ({ ...f, siteId: e.target.value, assetId: '' }))}>
                  {sites.data?.map((s) => (
                    <option key={s.id} value={s.id}>
                      {s.code} — {s.name}
                    </option>
                  ))}
                </SelectField>
              </>
            )}
            <Field label="Title *" maxLength={200} value={form.title} onChange={set('title')} error={error?.fieldError('title')} />
            <Field label="Regime *" maxLength={100} placeholder="Fire safety, LOLER, Legionella…" value={form.regime} onChange={set('regime')} error={error?.fieldError('regime')} />
            <Field label="Regulation or standard" maxLength={200} value={form.reference} onChange={set('reference')} />
            <SelectField label="Asset" value={form.assetId} onChange={set('assetId')} error={error?.fieldError('assetId')}>
              <option value="">Not about one asset</option>
              {assets.data?.items.map((a) => (
                <option key={a.id} value={a.id}>
                  {a.assetTag} — {a.name}
                </option>
              ))}
            </SelectField>
            <Field label="Repeat every *" type="number" min="1" max="366" value={form.intervalValue} onChange={set('intervalValue')} />
            <SelectField label="Unit" value={form.intervalUnit} onChange={set('intervalUnit')}>
              {RECURRENCE_UNITS.map((u) => (
                <option key={u} value={u}>
                  {u.toLowerCase()}(s)
                </option>
              ))}
            </SelectField>
            <Field
              label="Next due *"
              type="date"
              value={form.nextDueOn}
              onChange={set('nextDueOn')}
              hint={isNew ? undefined : 'Changing this by hand is recorded in the audit trail.'}
            />
          </div>
          <TextAreaField label="Description" maxLength={4000} value={form.description} onChange={set('description')} />
          {!isNew && <CheckboxField label="Active" checked={form.isActive} onChange={(isActive) => setForm((f) => ({ ...f, isActive }))} />}
          {canManage && (
            <SubmitButton busy={busy} busyLabel="Saving…">
              {isNew ? 'Create obligation' : 'Save'}
            </SubmitButton>
          )}
        </fieldset>
      </form>
    </div>
  )
}

function AttestCard({ obligation, onSaved }: { obligation: ObligationDetail; onSaved: (o: ObligationDetail) => void }) {
  const { hasPermission } = useAuth()
  const [form, setForm] = useState({
    performedOn: new Date().toISOString().slice(0, 10),
    outcome: 'Pass' as AttestationOutcome,
    performedBy: '',
    evidenceReference: '',
    notes: '',
    raiseWorkOrder: false,
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      onSaved(
        await complianceApi.attest(obligation.id, {
          performedOn: form.performedOn,
          outcome: form.outcome,
          performedBy: blankToNull(form.performedBy),
          evidenceReference: form.evidenceReference.trim(),
          notes: blankToNull(form.notes),
          raiseWorkOrder: form.outcome === 'Fail' && form.raiseWorkOrder,
        }),
      )
      setForm((f) => ({ ...f, evidenceReference: '', notes: '', raiseWorkOrder: false }))
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The check could not be recorded.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card card--accent">
      <h2 className="card__title">Record a check</h2>
      {error && <ErrorState error={error} title="Could not record the check" />}
      <form onSubmit={submit} noValidate>
        <div className="form-grid">
          <Field label="Performed on *" type="date" value={form.performedOn} onChange={(e) => setForm({ ...form, performedOn: e.target.value })} error={error?.fieldError('performedOn')} />
          <SelectField label="Outcome *" value={form.outcome} onChange={(e) => setForm({ ...form, outcome: e.target.value as AttestationOutcome })}>
            {ATTESTATION_OUTCOMES.map((o) => (
              <option key={o} value={o}>
                {humanize(o)}
              </option>
            ))}
          </SelectField>
          <Field
            label="Certificate or report number *"
            maxLength={200}
            value={form.evidenceReference}
            onChange={(e) => setForm({ ...form, evidenceReference: e.target.value })}
            error={error?.fieldError('evidenceReference')}
          />
          <Field label="Performed by" maxLength={200} placeholder="Engineer or contractor" value={form.performedBy} onChange={(e) => setForm({ ...form, performedBy: e.target.value })} />
        </div>
        <TextAreaField label="Findings" maxLength={4000} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
        {form.outcome === 'Fail' && hasPermission(Permissions.maintenance.create) && (
          <CheckboxField
            label="Raise a corrective work order"
            hint="Linked to this check, at the obligation's site and asset."
            checked={form.raiseWorkOrder}
            onChange={(raiseWorkOrder) => setForm({ ...form, raiseWorkOrder })}
          />
        )}
        <SubmitButton busy={busy} busyLabel="Recording…">
          Record check
        </SubmitButton>
      </form>
    </section>
  )
}

/** The platform audit trail. Needs `audit.read`. */
export function AuditTrailPage() {
  const [params, setParams] = useSearchParams()
  const [form, setForm] = useState({ eventType: params.get('eventType') ?? '', actorEmail: params.get('actorEmail') ?? '' })
  const query = {
    eventType: params.get('eventType') ?? undefined,
    actorEmail: params.get('actorEmail') ?? undefined,
    succeeded: params.get('failedOnly') === 'true' ? false : undefined,
    page: Number(params.get('page') ?? '1') || 1,
    pageSize: 50,
  }
  const entries = useResource((signal) => complianceApi.auditTrail(query, signal), [params.toString()])

  function apply(next: Record<string, string | undefined>) {
    const p = new URLSearchParams(params)
    for (const [k, v] of Object.entries(next)) {
      if (v) p.set(k, v)
      else p.delete(k)
    }
    if (!('page' in next)) p.delete('page')
    setParams(p)
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/compliance">← Compliance</Link>
      </p>
      <PageHeader title="Audit trail" subtitle="Every sign-in, permission change, approval and attestation, newest first. Nothing here can be edited." />

      <section className="card">
        <form
          className="filter-bar"
          role="search"
          onSubmit={(e) => {
            e.preventDefault()
            apply({ eventType: form.eventType.trim() || undefined, actorEmail: form.actorEmail.trim() || undefined })
          }}
        >
          <Field label="Event" placeholder="e.g. auth.login or admin.user" value={form.eventType} onChange={(e) => setForm({ ...form, eventType: e.target.value })} />
          <Field label="Actor" placeholder="Email contains…" value={form.actorEmail} onChange={(e) => setForm({ ...form, actorEmail: e.target.value })} />
          <div className="filter-bar__toggles">
            <CheckboxField label="Failures only" checked={params.get('failedOnly') === 'true'} onChange={(c) => apply({ failedOnly: c ? 'true' : undefined })} />
            <button type="submit" className="button button--primary">
              Search
            </button>
          </div>
        </form>
      </section>

      <section className="card card--flush">
        {entries.error ? (
          <div className="card__body">
            <ErrorState error={entries.error} />
          </div>
        ) : entries.loading && !entries.data ? (
          <LoadingState />
        ) : entries.data?.items.length === 0 ? (
          <div className="empty-state">Nothing matches.</div>
        ) : (
          entries.data && (
            <>
              <div className="table-wrap">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">When</th>
                      <th scope="col">Event</th>
                      <th scope="col">Actor</th>
                      <th scope="col">Subject</th>
                      <th scope="col">Details</th>
                    </tr>
                  </thead>
                  <tbody>
                    {entries.data.items.map((e) => (
                      <tr key={e.id}>
                        <td className="small">{formatDateTime(e.occurredAtUtc)}</td>
                        <td>
                          <code>{e.eventType}</code> {!e.succeeded && <Badge tone="danger">Failed</Badge>}
                        </td>
                        <td className="small">
                          {e.actorEmail ?? '—'}
                          {e.ipAddress && <div className="muted">{e.ipAddress}</div>}
                        </td>
                        <td className="small">{e.entityType ? `${e.entityType} ${e.entityId?.slice(0, 8) ?? ''}` : '—'}</td>
                        <td className="small mono audit-details">{e.details ?? ''}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="card__body">
                <Pagination
                  page={entries.data.page}
                  totalPages={entries.data.totalPages}
                  totalCount={entries.data.totalCount}
                  onChange={(page) => apply({ page: String(page) })}
                />
              </div>
            </>
          )
        )}
      </section>
    </div>
  )
}
