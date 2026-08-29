import { useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import { Link, useParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { OPERATIONAL_STATUSES } from '@/api/types'
import type { AssetDetail, AssetLifecycleEvent, AssetStatus } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { AssetStatusBadge, CriticalityBadge } from '@/components/AssetBadges'
import { Alert, SubmitButton } from '@/components/Form'
import {
  ErrorState,
  LoadingState,
  PageHeader,
  SelectField,
  TextAreaField,
  formatDate,
  formatDateTime,
  humanize,
} from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

type Action = 'status' | 'move' | 'retire' | 'dispose' | null

export function AssetDetailPage() {
  const { id = '' } = useParams()
  const { hasPermission } = useAuth()
  const asset = useResource(() => assetsApi.get(id), [id])
  const history = useResource(() => assetsApi.history(id), [id])
  const [action, setAction] = useState<Action>(null)
  const [notice, setNotice] = useState<string | null>(null)

  if (asset.loading && !asset.data) return <LoadingState label="Loading asset…" />
  if (asset.error || !asset.data) return <ErrorState error={asset.error} title="Could not load this asset" />

  const a = asset.data
  const retired = a.status === 'Retired' || a.status === 'Disposed'

  function done(updated: AssetDetail, message: string) {
    asset.setData(updated)
    history.reload()
    setAction(null)
    setNotice(message)
  }

  const canUpdate = hasPermission(Permissions.assets.update) && !retired
  const canMove = hasPermission(Permissions.assets.transfer) && !retired
  const canRetire = hasPermission(Permissions.assets.retire)

  return (
    <div className="stack">
      <p className="small">
        <Link to="/assets">← Asset register</Link>
      </p>

      <PageHeader
        title={
          <>
            <span className="mono">{a.assetTag}</span> · {a.name}
          </>
        }
        subtitle={
          <span className="badge-row">
            <AssetStatusBadge status={a.status} />
            <CriticalityBadge criticality={a.criticality} />
            <span>
              {a.siteCode} — {a.siteName}
              {a.locationPath ? ` · ${a.locationPath}` : ''}
            </span>
          </span>
        }
        actions={
          <>
            {hasPermission(Permissions.maintenance.read) && (
              <Link className="button button--ghost" to={`/maintenance?assetId=${a.id}&includeClosed=true`}>
                Work orders
              </Link>
            )}
            {hasPermission(Permissions.maintenance.create) && !retired && (
              <Link className="button button--ghost" to={`/maintenance/new?assetId=${a.id}`}>
                Raise work order
              </Link>
            )}
            {canUpdate && (
              <Link className="button button--ghost" to={`/assets/${a.id}/edit`}>
                Edit
              </Link>
            )}
            {canUpdate && (
              <button type="button" className="button button--ghost" onClick={() => setAction('status')}>
                Change status
              </button>
            )}
            {canMove && (
              <button type="button" className="button button--ghost" onClick={() => setAction('move')}>
                Move
              </button>
            )}
            {canRetire && !retired && (
              <button type="button" className="button button--ghost" onClick={() => setAction('retire')}>
                Retire
              </button>
            )}
            {canRetire && a.status !== 'Disposed' && (
              <button type="button" className="button button--danger" onClick={() => setAction('dispose')}>
                Dispose
              </button>
            )}
          </>
        }
      />

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}

      {retired && (
        <Alert tone="info" title={a.status === 'Disposed' ? 'Disposed of' : 'Retired'}>
          <p>
            This asset left service on {formatDateTime(a.retiredAtUtc)}
            {a.retirementReason ? ` — ${a.retirementReason}` : ''}. Its record is kept as history and can no longer be changed.
          </p>
        </Alert>
      )}

      {action === 'status' && <StatusPanel asset={a} onCancel={() => setAction(null)} onDone={done} />}
      {action === 'move' && <MovePanel asset={a} onCancel={() => setAction(null)} onDone={done} />}
      {(action === 'retire' || action === 'dispose') && (
        <RetirePanel asset={a} dispose={action === 'dispose'} onCancel={() => setAction(null)} onDone={done} />
      )}

      <section className="card">
        <h2 className="card__title">Details</h2>
        <dl className="detail-grid">
          <Detail label="Category">
            {a.categoryName} <span className="muted small mono">{a.categoryPath}</span>
          </Detail>
          <Detail label="Manufacturer">{a.manufacturer}</Detail>
          <Detail label="Model">{a.model}</Detail>
          <Detail label="Serial number">{a.serialNumber}</Detail>
          <Detail label="Barcode">{a.barcode}</Detail>
          <Detail label="Commissioned">{formatDate(a.commissionedOn)}</Detail>
          <Detail label="Purchased">{formatDate(a.purchaseDate)}</Detail>
          <Detail label="Purchase cost">
            {a.purchaseCost != null ? `${a.purchaseCost.toLocaleString()} ${a.currencyCode ?? ''}` : undefined}
          </Detail>
          <Detail label="Warranty until">{formatDate(a.warrantyExpiresOn)}</Detail>
          <Detail label="Expected life">{a.expectedLifeMonths ? `${a.expectedLifeMonths} months` : undefined}</Detail>
          <Detail label="Registered">{formatDateTime(a.createdAtUtc)}</Detail>
          <Detail label="Last changed">{formatDateTime(a.updatedAtUtc)}</Detail>
        </dl>
        {a.description && <p className="prose">{a.description}</p>}
        {a.notes && (
          <>
            <h3 className="section-label">Notes</h3>
            <p className="prose">{a.notes}</p>
          </>
        )}
      </section>

      {(a.parentAsset || a.components.length > 0) && (
        <section className="card">
          <h2 className="card__title">Assembly</h2>
          {a.parentAsset && (
            <p>
              Component of{' '}
              <Link to={`/assets/${a.parentAsset.id}`}>
                <span className="mono">{a.parentAsset.assetTag}</span> {a.parentAsset.name}
              </Link>
            </p>
          )}
          {a.components.length > 0 && (
            <ul className="plain-list">
              {a.components.map((c) => (
                <li key={c.id}>
                  <Link to={`/assets/${c.id}`}>
                    <span className="mono">{c.assetTag}</span> {c.name}
                  </Link>{' '}
                  <AssetStatusBadge status={c.status} />
                </li>
              ))}
            </ul>
          )}
        </section>
      )}

      <section className="card">
        <h2 className="card__title">History</h2>
        {history.loading && !history.data ? (
          <LoadingState label="Loading history…" />
        ) : history.error ? (
          <ErrorState error={history.error} title="Could not load the history" />
        ) : (
          <ol className="timeline">
            {history.data?.map((event) => (
              <li key={event.id} className="timeline__item">
                <div className="timeline__when muted small">{formatDateTime(event.occurredAtUtc)}</div>
                <div>
                  <strong>{humanize(event.eventType)}</strong> <span className="muted small">{event.actorEmail ?? 'system'}</span>
                  <div>{describeEvent(event)}</div>
                  {event.notes && <div className="muted">{event.notes}</div>}
                </div>
              </li>
            ))}
          </ol>
        )}
      </section>
    </div>
  )
}

function Detail({ label, children }: { label: string; children: ReactNode }) {
  const empty = children === undefined || children === null || children === '' || children === '—'
  return (
    <div>
      <dt>{label}</dt>
      <dd>{empty ? <span className="muted">—</span> : children}</dd>
    </div>
  )
}

function describeEvent(event: AssetLifecycleEvent): string {
  switch (event.eventType) {
    case 'Transferred':
      return `${event.fromSiteName ?? '?'} → ${event.toSiteName ?? '?'}${event.toLocationPath ? ` (${event.toLocationPath})` : ''}`
    case 'Relocated':
      return `${event.fromLocationPath ?? 'Not placed'} → ${event.toLocationPath ?? 'Not placed'}`
    case 'Updated': {
      try {
        const parsed = JSON.parse(event.details ?? '{}') as { changed?: string[] }
        return parsed.changed?.length ? `Changed: ${parsed.changed.map(humanize).join(', ')}` : ''
      } catch {
        return ''
      }
    }
    default:
      if (event.fromStatus && event.toStatus) return `${humanize(event.fromStatus)} → ${humanize(event.toStatus)}`
      if (event.toStatus) return `Status: ${humanize(event.toStatus)}`
      return ''
  }
}

interface PanelProps {
  asset: AssetDetail
  onCancel: () => void
  onDone: (asset: AssetDetail, message: string) => void
}

function usePanelSubmit(run: () => Promise<void>) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await run()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The change could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return { busy, error, submit }
}

function StatusPanel({ asset, onCancel, onDone }: PanelProps) {
  const options = OPERATIONAL_STATUSES.filter((s) => s !== asset.status)
  const [status, setStatus] = useState<AssetStatus>(options[0] ?? 'InService')
  const [notes, setNotes] = useState('')
  const { busy, error, submit } = usePanelSubmit(async () => {
    const updated = await assetsApi.changeStatus(asset.id, status, notes.trim() || undefined)
    onDone(updated, `Status changed to ${humanize(updated.status)}.`)
  })

  return (
    <section className="card card--accent">
      <h2 className="card__title">Change status</h2>
      {asset.status === 'Planned' && (
        <p className="muted">This is the asset's first move out of Planned, so it will be recorded as commissioned.</p>
      )}
      {error !== null && <ErrorState error={error} title="Could not change the status" />}
      <form onSubmit={submit} className="form-narrow">
        <SelectField label="New status" value={status} onChange={(e) => setStatus(e.target.value as AssetStatus)}>
          {options.map((s) => (
            <option key={s} value={s}>
              {humanize(s)}
            </option>
          ))}
        </SelectField>
        <TextAreaField label="Notes (optional)" value={notes} maxLength={2000} onChange={(e) => setNotes(e.target.value)} />
        <PanelButtons busy={busy} onCancel={onCancel} label="Change status" />
      </form>
    </section>
  )
}

function MovePanel({ asset, onCancel, onDone }: PanelProps) {
  const [siteId, setSiteId] = useState(asset.siteId)
  const [locationId, setLocationId] = useState(asset.locationId ?? '')
  const [notes, setNotes] = useState('')
  const sites = useResource(() => sitesApi.accessible(), [])
  const locations = useResource(() => sitesApi.locations(siteId), [siteId])
  const isTransfer = siteId !== asset.siteId

  const { busy, error, submit } = usePanelSubmit(async () => {
    const updated = await assetsApi.move(asset.id, siteId, locationId || null, notes.trim() || undefined)
    onDone(updated, isTransfer ? `Transferred to ${updated.siteName}.` : 'Location updated.')
  })

  return (
    <section className="card card--accent">
      <h2 className="card__title">Move asset</h2>
      <p className="muted">
        Moving to another site is a transfer: it changes who can see this asset, and it is recorded in the audit trail.
      </p>
      {error !== null && <ErrorState error={error} title="Could not move the asset" />}
      <form onSubmit={submit} className="form-narrow">
        <SelectField
          label="Site"
          value={siteId}
          onChange={(e) => {
            setSiteId(e.target.value)
            setLocationId('')
          }}
        >
          {sites.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {s.code} — {s.name}
            </option>
          ))}
        </SelectField>
        <SelectField label="Location" value={locationId} onChange={(e) => setLocationId(e.target.value)}>
          <option value="">Not placed</option>
          {locations.data?.map((l) => (
            <option key={l.id} value={l.id}>
              {'  '.repeat(l.depth)}
              {l.code} — {l.name}
            </option>
          ))}
        </SelectField>
        <TextAreaField label="Notes (optional)" value={notes} maxLength={2000} onChange={(e) => setNotes(e.target.value)} />
        <PanelButtons busy={busy} onCancel={onCancel} label={isTransfer ? 'Transfer' : 'Relocate'} />
      </form>
    </section>
  )
}

function RetirePanel({ asset, dispose, onCancel, onDone }: PanelProps & { dispose: boolean }) {
  const [reason, setReason] = useState('')
  const { busy, error, submit } = usePanelSubmit(async () => {
    const updated = dispose
      ? await assetsApi.dispose(asset.id, reason.trim() || undefined)
      : await assetsApi.retire(asset.id, reason.trim() || undefined)
    onDone(updated, dispose ? 'Recorded as disposed of.' : 'Asset retired.')
  })

  return (
    <section className="card card--danger">
      <h2 className="card__title">{dispose ? 'Dispose of asset' : 'Retire asset'}</h2>
      <p className="muted">
        {dispose
          ? 'Records that the asset has physically left the estate. This cannot be undone.'
          : 'Takes the asset out of service for good. It stays in the register and in every report as history, and can no longer be edited.'}
      </p>
      {error !== null && <ErrorState error={error} title={dispose ? 'Could not dispose of the asset' : 'Could not retire the asset'} />}
      <form onSubmit={submit} className="form-narrow">
        <TextAreaField label="Reason" value={reason} maxLength={400} onChange={(e) => setReason(e.target.value)} />
        <PanelButtons busy={busy} onCancel={onCancel} label={dispose ? 'Dispose' : 'Retire'} />
      </form>
    </section>
  )
}

function PanelButtons({ busy, onCancel, label }: { busy: boolean; onCancel: () => void; label: string }) {
  return (
    <div className="button-row">
      <SubmitButton busy={busy} busyLabel="Saving…">
        {label}
      </SubmitButton>
      <button type="button" className="button button--ghost" onClick={onCancel} disabled={busy}>
        Cancel
      </button>
    </div>
  )
}
