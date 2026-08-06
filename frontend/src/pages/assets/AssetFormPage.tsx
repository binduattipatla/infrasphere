import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { ApiError, ErrorCodes } from '@/api/errors'
import { CRITICALITIES } from '@/api/types'
import type { AssetDetail, AssetFields } from '@/api/types'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { ErrorState, LoadingState, PageHeader, SelectField, TextAreaField, blankToNull, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

interface FormState {
  assetTag: string
  name: string
  description: string
  categoryId: string
  siteId: string
  locationId: string
  parentAssetId: string
  criticality: string
  initialStatus: 'Planned' | 'InService'
  manufacturer: string
  model: string
  serialNumber: string
  barcode: string
  purchaseDate: string
  purchaseCost: string
  currencyCode: string
  commissionedOn: string
  warrantyExpiresOn: string
  expectedLifeMonths: string
  notes: string
}

const EMPTY: FormState = {
  assetTag: '',
  name: '',
  description: '',
  categoryId: '',
  siteId: '',
  locationId: '',
  parentAssetId: '',
  criticality: '',
  initialStatus: 'Planned',
  manufacturer: '',
  model: '',
  serialNumber: '',
  barcode: '',
  purchaseDate: '',
  purchaseCost: '',
  currencyCode: '',
  commissionedOn: '',
  warrantyExpiresOn: '',
  expectedLifeMonths: '',
  notes: '',
}

function fromAsset(a: AssetDetail): FormState {
  return {
    assetTag: a.assetTag,
    name: a.name,
    description: a.description ?? '',
    categoryId: a.categoryId,
    siteId: a.siteId,
    locationId: a.locationId ?? '',
    parentAssetId: a.parentAsset?.id ?? '',
    criticality: a.criticality,
    initialStatus: 'Planned',
    manufacturer: a.manufacturer ?? '',
    model: a.model ?? '',
    serialNumber: a.serialNumber ?? '',
    barcode: a.barcode ?? '',
    purchaseDate: a.purchaseDate ?? '',
    purchaseCost: a.purchaseCost != null ? String(a.purchaseCost) : '',
    currencyCode: a.currencyCode ?? '',
    commissionedOn: a.commissionedOn ?? '',
    warrantyExpiresOn: a.warrantyExpiresOn ?? '',
    expectedLifeMonths: a.expectedLifeMonths != null ? String(a.expectedLifeMonths) : '',
    notes: a.notes ?? '',
  }
}

/**
 * Registers a new asset, or edits one (`/assets/:id/edit`).
 *
 * Site and location are chosen only on registration. Afterwards they change through
 * Move, which has its own permission and its own entry in the history.
 */
export function AssetFormPage() {
  const { id } = useParams()
  const editing = Boolean(id)
  const navigate = useNavigate()

  const existing = useResource(() => (id ? assetsApi.get(id) : Promise.resolve(null)), [id])
  const categories = useResource(() => assetsApi.categories(), [])
  const sites = useResource(() => sitesApi.accessible(), [])

  const [form, setForm] = useState<FormState>(EMPTY)
  const [version, setVersion] = useState<number | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (existing.data) {
      setForm(fromAsset(existing.data))
      setVersion(existing.data.version)
    }
  }, [existing.data])

  // Default the site for a new asset once the user's sites are known.
  useEffect(() => {
    if (!editing && !form.siteId && sites.data?.[0]) {
      setForm((f) => ({ ...f, siteId: sites.data![0]!.id }))
    }
  }, [editing, form.siteId, sites.data])

  const locations = useResource(
    () => (form.siteId ? sitesApi.locations(form.siteId) : Promise.resolve([])),
    [form.siteId],
  )

  // Possible parents: other assets at the same site.
  const parents = useResource(
    () => (form.siteId ? assetsApi.search({ siteId: form.siteId, pageSize: 200 }) : Promise.resolve(null)),
    [form.siteId],
  )

  function set<K extends keyof FormState>(field: K) {
    return (event: { target: { value: string } }) => setForm((f) => ({ ...f, [field]: event.target.value as FormState[K] }))
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setBusy(true)

    const fields: AssetFields = {
      assetTag: form.assetTag.trim(),
      name: form.name.trim(),
      description: blankToNull(form.description),
      categoryId: form.categoryId,
      parentAssetId: form.parentAssetId || null,
      criticality: (form.criticality || null) as AssetFields['criticality'],
      manufacturer: blankToNull(form.manufacturer),
      model: blankToNull(form.model),
      serialNumber: blankToNull(form.serialNumber),
      barcode: blankToNull(form.barcode),
      purchaseDate: form.purchaseDate || null,
      purchaseCost: numberOrNull(form.purchaseCost),
      currencyCode: blankToNull(form.currencyCode),
      warrantyExpiresOn: form.warrantyExpiresOn || null,
      expectedLifeMonths: numberOrNull(form.expectedLifeMonths),
      notes: blankToNull(form.notes),
      commissionedOn: form.commissionedOn || null,
    }

    try {
      const saved =
        editing && id
          ? await assetsApi.update(id, { ...fields, version: version ?? 0 })
          : await assetsApi.create({
              ...fields,
              siteId: form.siteId,
              locationId: form.locationId || null,
              initialStatus: form.initialStatus,
            })
      navigate(`/assets/${saved.id}`, { replace: editing })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The asset could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  if (editing && existing.loading && !existing.data) return <LoadingState label="Loading asset…" />
  if (editing && existing.error) return <ErrorState error={existing.error} title="Could not load this asset" />

  const stale = error?.code === ErrorCodes.concurrentUpdate
  const parentOptions = (parents.data?.items ?? []).filter((a) => a.id !== id)
  const selectableCategories = (categories.data ?? []).filter((c) => c.isActive || c.id === form.categoryId)

  return (
    <div className="stack">
      <p className="small">
        <Link to={editing ? `/assets/${id}` : '/assets'}>← {editing ? 'Back to asset' : 'Asset register'}</Link>
      </p>

      <PageHeader
        title={editing ? `Edit ${existing.data?.assetTag ?? 'asset'}` : 'Register an asset'}
        subtitle={editing ? 'Changes are recorded in the asset history.' : 'Fields marked * are required.'}
      />

      {stale && (
        <Alert tone="error" title="Someone else changed this asset">
          <p>
            It was saved by someone else after you opened it. Reload to see their changes, then make yours again.{' '}
            <button type="button" className="link-button" onClick={() => existing.reload()}>
              Reload
            </button>
          </p>
        </Alert>
      )}
      {error && !stale && <ErrorState error={error} title="Could not save the asset" />}

      {sites.data && sites.data.length === 0 && !editing && (
        <Alert tone="info" title="No sites available">
          <p>You do not have access to any active site, so there is nowhere to register an asset yet.</p>
        </Alert>
      )}

      <form className="card" onSubmit={handleSubmit} noValidate>
        <h2 className="section-label">Identity</h2>
        <div className="form-grid">
          <Field
            label="Asset tag *"
            value={form.assetTag}
            onChange={set('assetTag')}
            maxLength={64}
            hint="The printed label. Unique across the estate."
            error={error?.fieldError('assetTag')}
            required
          />
          <Field label="Name *" value={form.name} onChange={set('name')} maxLength={200} error={error?.fieldError('name')} required />
          <SelectField label="Category *" value={form.categoryId} onChange={set('categoryId')} error={error?.fieldError('categoryId')}>
            <option value="">Choose a category</option>
            {selectableCategories.map((c) => (
              <option key={c.id} value={c.id}>
                {'  '.repeat(c.depth)}
                {c.name}
              </option>
            ))}
          </SelectField>
          <SelectField
            label="Criticality"
            value={form.criticality}
            onChange={set('criticality')}
            hint={editing ? undefined : "Leave blank to use the category's default."}
          >
            <option value="">{editing ? 'Keep current' : 'Category default'}</option>
            {CRITICALITIES.map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </SelectField>
        </div>
        <TextAreaField label="Description" value={form.description} onChange={set('description')} maxLength={2000} />

        <h2 className="section-label">Placement</h2>
        <div className="form-grid">
          {editing ? (
            <p className="muted">
              At <strong>{existing.data?.siteName}</strong>
              {existing.data?.locationPath ? `, ${existing.data.locationPath}` : ', not placed'}. Use <em>Move</em> on the
              asset page to change this.
            </p>
          ) : (
            <>
              <SelectField
                label="Site *"
                value={form.siteId}
                onChange={(e) => setForm((f) => ({ ...f, siteId: e.target.value, locationId: '', parentAssetId: '' }))}
                error={error?.fieldError('siteId')}
              >
                {sites.data?.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.code} — {s.name}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Location" value={form.locationId} onChange={set('locationId')} error={error?.fieldError('locationId')}>
                <option value="">Not placed yet</option>
                {locations.data?.map((l) => (
                  <option key={l.id} value={l.id}>
                    {'  '.repeat(l.depth)}
                    {l.code} — {l.name}
                  </option>
                ))}
              </SelectField>
              <SelectField
                label="Starting status"
                value={form.initialStatus}
                onChange={set('initialStatus')}
                hint="In service registers equipment that is already running."
              >
                <option value="Planned">Planned</option>
                <option value="InService">In service</option>
              </SelectField>
            </>
          )}
          <SelectField
            label="Component of"
            value={form.parentAssetId}
            onChange={set('parentAssetId')}
            error={error?.fieldError('parentAssetId')}
            hint="For a part of a larger assembly at the same site."
          >
            <option value="">Not a component</option>
            {parentOptions.map((a) => (
              <option key={a.id} value={a.id}>
                {a.assetTag} — {a.name}
              </option>
            ))}
          </SelectField>
        </div>

        <h2 className="section-label">Equipment</h2>
        <div className="form-grid">
          <Field label="Manufacturer" value={form.manufacturer} onChange={set('manufacturer')} maxLength={150} />
          <Field label="Model" value={form.model} onChange={set('model')} maxLength={150} />
          <Field label="Serial number" value={form.serialNumber} onChange={set('serialNumber')} maxLength={150} />
          <Field
            label="Barcode"
            value={form.barcode}
            onChange={set('barcode')}
            maxLength={128}
            hint="Only if it differs from the tag."
            error={error?.fieldError('barcode')}
          />
        </div>

        <h2 className="section-label">Lifecycle and cost</h2>
        <div className="form-grid">
          <Field label="Purchase date" type="date" value={form.purchaseDate} onChange={set('purchaseDate')} />
          <Field label="Commissioned on" type="date" value={form.commissionedOn} onChange={set('commissionedOn')} />
          <Field
            label="Purchase cost"
            type="number"
            min="0"
            step="0.01"
            value={form.purchaseCost}
            onChange={set('purchaseCost')}
            error={error?.fieldError('purchaseCost')}
          />
          <Field
            label="Currency"
            value={form.currencyCode}
            onChange={set('currencyCode')}
            maxLength={3}
            placeholder="USD"
            error={error?.fieldError('currencyCode')}
          />
          <Field label="Warranty expires" type="date" value={form.warrantyExpiresOn} onChange={set('warrantyExpiresOn')} />
          <Field
            label="Expected life (months)"
            type="number"
            min="1"
            max="1200"
            value={form.expectedLifeMonths}
            onChange={set('expectedLifeMonths')}
            error={error?.fieldError('expectedLifeMonths')}
          />
        </div>

        <TextAreaField label="Notes" value={form.notes} onChange={set('notes')} maxLength={4000} rows={4} />

        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Saving…">
            {editing ? 'Save changes' : 'Register asset'}
          </SubmitButton>
          <Link className="button button--ghost" to={editing ? `/assets/${id}` : '/assets'}>
            Cancel
          </Link>
        </div>
      </form>
    </div>
  )
}
