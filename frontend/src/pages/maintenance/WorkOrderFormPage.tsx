import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { ApiError, ErrorCodes } from '@/api/errors'
import { maintenanceApi } from '@/api/maintenance'
import { WORK_ORDER_PRIORITIES } from '@/api/types'
import type { WorkOrderPriority, WorkOrderType } from '@/api/types'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { ErrorState, LoadingState, PageHeader, SelectField, TextAreaField, blankToNull, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/** `<input type="datetime-local">` speaks local time without a zone; the API speaks UTC. */
function toLocalInput(utc: string | undefined): string {
  if (!utc) return ''
  const date = new Date(utc)
  const offset = date.getTimezoneOffset() * 60_000
  return new Date(date.getTime() - offset).toISOString().slice(0, 16)
}

function fromLocalInput(local: string): string | null {
  return local ? new Date(local).toISOString() : null
}

/**
 * Raises a work order (`/maintenance/new`, optionally `?assetId=` or `?serviceRequestId=`),
 * or edits one before work starts (`/maintenance/work-orders/:id/edit`).
 */
export function WorkOrderFormPage() {
  const { id } = useParams()
  const [params] = useSearchParams()
  const editing = Boolean(id)
  const navigate = useNavigate()

  const existing = useResource(() => (id ? maintenanceApi.get(id) : Promise.resolve(null)), [id])
  const sites = useResource(() => sitesApi.accessible(), [])
  const presetAsset = params.get('assetId')
  const preset = useResource(() => (presetAsset ? assetsApi.get(presetAsset) : Promise.resolve(null)), [presetAsset])

  const [form, setForm] = useState({
    title: params.get('title') ?? '',
    description: params.get('description') ?? '',
    type: 'Reactive' as WorkOrderType,
    priority: 'Medium' as WorkOrderPriority,
    siteId: params.get('siteId') ?? '',
    assetId: presetAsset ?? '',
    dueAt: '',
    estimatedCost: '',
    currencyCode: '',
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const w = existing.data
    if (!w) return
    setForm({
      title: w.title,
      description: w.description ?? '',
      type: w.type,
      priority: w.priority,
      siteId: w.siteId,
      assetId: w.assetId ?? '',
      dueAt: toLocalInput(w.dueAtUtc),
      estimatedCost: w.estimatedCost != null ? String(w.estimatedCost) : '',
      currencyCode: w.currencyCode ?? '',
    })
  }, [existing.data])

  useEffect(() => {
    if (preset.data) setForm((f) => ({ ...f, siteId: preset.data!.siteId, assetId: preset.data!.id }))
  }, [preset.data])

  useEffect(() => {
    if (!editing && !form.siteId && sites.data?.[0]) setForm((f) => ({ ...f, siteId: sites.data![0]!.id }))
  }, [editing, form.siteId, sites.data])

  const assets = useResource(
    () => (form.siteId && !editing ? assetsApi.search({ siteId: form.siteId, pageSize: 200 }) : Promise.resolve(null)),
    [form.siteId, editing],
  )

  const set = (field: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [field]: e.target.value }))

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const saved =
        editing && id && existing.data
          ? await maintenanceApi.update(id, {
              title: form.title.trim(),
              description: blankToNull(form.description),
              priority: form.priority,
              dueAtUtc: fromLocalInput(form.dueAt),
              estimatedCost: numberOrNull(form.estimatedCost),
              currencyCode: blankToNull(form.currencyCode),
              version: existing.data.version,
            })
          : await maintenanceApi.create({
              title: form.title.trim(),
              description: blankToNull(form.description),
              type: form.type,
              priority: form.priority,
              siteId: form.siteId,
              assetId: form.assetId || null,
              dueAtUtc: fromLocalInput(form.dueAt),
              estimatedCost: numberOrNull(form.estimatedCost),
              currencyCode: blankToNull(form.currencyCode),
              serviceRequestId: params.get('serviceRequestId'),
            })
      navigate(`/maintenance/work-orders/${saved.id}`, { replace: editing })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The work order could not be saved.'))
      setBusy(false)
    }
  }

  if (editing && existing.loading && !existing.data) return <LoadingState />
  if (editing && existing.error) return <ErrorState error={existing.error} />

  return (
    <div className="stack">
      <p className="small">
        <Link to={editing ? `/maintenance/work-orders/${id}` : '/maintenance'}>← {editing ? 'Back to work order' : 'Work orders'}</Link>
      </p>
      <PageHeader title={editing ? `Edit ${existing.data?.reference ?? ''}` : 'New work order'} />

      {error?.code === ErrorCodes.concurrentUpdate ? (
        <Alert tone="error" title="Someone else changed this work order">
          <p>
            Reload to see their changes, then make yours again.{' '}
            <button type="button" className="link-button" onClick={() => existing.reload()}>
              Reload
            </button>
          </p>
        </Alert>
      ) : (
        error && <ErrorState error={error} title="Could not save the work order" />
      )}

      <form className="card" onSubmit={handleSubmit} noValidate>
        <Field label="Title *" maxLength={200} value={form.title} onChange={set('title')} error={error?.fieldError('title')} />
        <TextAreaField label="Description" maxLength={4000} rows={4} value={form.description} onChange={set('description')} />

        <div className="form-grid">
          {!editing && (
            <>
              <SelectField label="Site *" value={form.siteId} onChange={(e) => setForm((f) => ({ ...f, siteId: e.target.value, assetId: '' }))}>
                {sites.data?.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.code} — {s.name}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Asset" value={form.assetId} onChange={set('assetId')} error={error?.fieldError('assetId')}>
                <option value="">No particular asset</option>
                {assets.data?.items.map((a) => (
                  <option key={a.id} value={a.id}>
                    {a.assetTag} — {a.name}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Type" value={form.type} onChange={set('type')} error={error?.fieldError('type')}>
                <option value="Reactive">Reactive</option>
                <option value="Corrective">Corrective</option>
                <option value="Inspection">Inspection</option>
              </SelectField>
            </>
          )}
          <SelectField label="Priority" value={form.priority} onChange={set('priority')}>
            {WORK_ORDER_PRIORITIES.map((p) => (
              <option key={p} value={p}>
                {p}
              </option>
            ))}
          </SelectField>
          <Field label="Due" type="datetime-local" value={form.dueAt} onChange={set('dueAt')} />
          <Field
            label="Estimated cost"
            type="number"
            min="0"
            step="0.01"
            value={form.estimatedCost}
            onChange={set('estimatedCost')}
            hint="Above the approval threshold, the job must be approved before assignment."
            error={error?.fieldError('estimatedCost')}
          />
          <Field label="Currency" maxLength={3} placeholder="USD" value={form.currencyCode} onChange={set('currencyCode')} error={error?.fieldError('currencyCode')} />
        </div>

        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Saving…">
            {editing ? 'Save changes' : 'Raise work order'}
          </SubmitButton>
          <Link className="button button--ghost" to={editing ? `/maintenance/work-orders/${id}` : '/maintenance'}>
            Cancel
          </Link>
        </div>
      </form>
    </div>
  )
}
