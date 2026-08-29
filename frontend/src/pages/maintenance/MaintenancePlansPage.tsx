import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { assetsApi, sitesApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { maintenanceApi } from '@/api/maintenance'
import { RECURRENCE_UNITS, WORK_ORDER_PRIORITIES } from '@/api/types'
import type { PpmGenerationResult, RecurrenceUnit, WorkOrderPriority } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { PriorityBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, SelectField, TextAreaField, formatDate, formatDateTime, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

function every(unit: RecurrenceUnit, value: number): string {
  const name = unit.toLowerCase()
  return value === 1 ? `Every ${name}` : `Every ${value} ${name}s`
}

export function MaintenancePlansPage() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.maintenance.managePpm)
  const plans = useResource(() => maintenanceApi.plans(), [])
  const [result, setResult] = useState<PpmGenerationResult | null>(null)
  const [generating, setGenerating] = useState(false)
  const [error, setError] = useState<unknown>(null)

  async function generate() {
    setGenerating(true)
    setError(null)
    try {
      setResult(await maintenanceApi.generate())
      plans.reload()
    } catch (cause) {
      setError(cause)
    } finally {
      setGenerating(false)
    }
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/maintenance">← Work orders</Link>
      </p>
      <PageHeader
        title="Maintenance plans"
        subtitle="Planned preventive maintenance. Due work is raised automatically every hour, a plan's lead time ahead of its due date."
        actions={
          canManage && (
            <>
              <button type="button" className="button button--ghost" onClick={() => void generate()} disabled={generating}>
                {generating ? 'Raising…' : 'Raise due work now'}
              </button>
              <Link className="button button--primary" to="/maintenance/plans/new">
                New plan
              </Link>
            </>
          )
        }
      />

      {result && (
        <Alert tone="success">
          <p>
            {result.workOrdersCreated} work {result.workOrdersCreated === 1 ? 'order' : 'orders'} raised from {result.plansProcessed}{' '}
            {result.plansProcessed === 1 ? 'plan' : 'plans'}
            {result.dueDatesSkipped > 0 ? `; ${result.dueDatesSkipped} missed due dates rolled over` : ''}.
          </p>
        </Alert>
      )}
      {error !== null && <ErrorState error={error} title="Could not raise due work" />}

      <section className="card card--flush">
        {plans.loading && !plans.data ? (
          <LoadingState />
        ) : plans.error ? (
          <div className="card__body">
            <ErrorState error={plans.error} />
          </div>
        ) : plans.data?.length === 0 ? (
          <div className="empty-state">No maintenance plans yet.</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Plan</th>
                  <th scope="col">Target</th>
                  <th scope="col">Site</th>
                  <th scope="col">Frequency</th>
                  <th scope="col">Next due</th>
                  <th scope="col">Priority</th>
                </tr>
              </thead>
              <tbody>
                {plans.data?.map((p) => (
                  <tr key={p.id} className={p.isActive ? undefined : 'row--inactive'}>
                    <td>
                      <Link to={`/maintenance/plans/${p.id}`}>{p.name}</Link> {!p.isActive && <Badge>Paused</Badge>}
                    </td>
                    <td>{p.assetTag ? <span className="mono small">{p.assetTag}</span> : `All ${p.categoryName ?? ''}`}</td>
                    <td>{p.siteCode}</td>
                    <td>{every(p.intervalUnit, p.intervalValue)}</td>
                    <td>{formatDate(p.nextDueOn)}</td>
                    <td>
                      <PriorityBadge priority={p.priority} />
                    </td>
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

/** Create (`/maintenance/plans/new`) or edit (`/maintenance/plans/:id`) a plan. */
export function MaintenancePlanFormPage() {
  const { id } = useParams()
  const editing = Boolean(id)
  const navigate = useNavigate()
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.maintenance.managePpm)

  const existing = useResource(() => (id ? maintenanceApi.plan(id) : Promise.resolve(null)), [id])
  const sites = useResource(() => sitesApi.accessible(), [])
  const categories = useResource(() => assetsApi.categories(), [])

  const [form, setForm] = useState({
    name: '',
    instructions: '',
    siteId: '',
    targetKind: 'asset' as 'asset' | 'category',
    assetId: '',
    categoryId: '',
    intervalUnit: 'Month' as RecurrenceUnit,
    intervalValue: '1',
    nextDueOn: '',
    leadDays: '7',
    priority: 'Medium' as WorkOrderPriority,
    estimatedMinutes: '',
    isActive: true,
    tasks: '',
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const p = existing.data
    if (!p) return
    setForm({
      name: p.name,
      instructions: p.instructions ?? '',
      siteId: p.siteId,
      targetKind: p.assetId ? 'asset' : 'category',
      assetId: p.assetId ?? '',
      categoryId: p.categoryId ?? '',
      intervalUnit: p.intervalUnit,
      intervalValue: String(p.intervalValue),
      nextDueOn: p.nextDueOn,
      leadDays: String(p.leadDays),
      priority: p.priority,
      estimatedMinutes: p.estimatedMinutes != null ? String(p.estimatedMinutes) : '',
      isActive: p.isActive,
      tasks: p.tasks.join('\n'),
    })
  }, [existing.data])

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
    setNotice(null)

    const fields = {
      name: form.name.trim(),
      instructions: form.instructions.trim() || null,
      intervalUnit: form.intervalUnit,
      intervalValue: numberOrNull(form.intervalValue) ?? 1,
      nextDueOn: form.nextDueOn,
      leadDays: numberOrNull(form.leadDays) ?? 0,
      priority: form.priority,
      estimatedMinutes: numberOrNull(form.estimatedMinutes),
      tasks: form.tasks
        .split('\n')
        .map((t) => t.trim())
        .filter(Boolean),
    }

    try {
      if (editing && id) {
        existing.setData(await maintenanceApi.updatePlan(id, { ...fields, isActive: form.isActive }))
        setNotice('Plan saved.')
      } else {
        const created = await maintenanceApi.createPlan({
          ...fields,
          siteId: form.siteId,
          assetId: form.targetKind === 'asset' ? form.assetId || null : null,
          categoryId: form.targetKind === 'category' ? form.categoryId || null : null,
        })
        navigate(`/maintenance/plans/${created.id}`, { replace: true })
      }
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The plan could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  if (editing && existing.loading && !existing.data) return <LoadingState />
  if (editing && existing.error) return <ErrorState error={existing.error} />

  const p = existing.data

  return (
    <div className="stack">
      <p className="small">
        <Link to="/maintenance/plans">← Maintenance plans</Link>
      </p>
      <PageHeader
        title={editing ? p?.name ?? 'Plan' : 'New maintenance plan'}
        subtitle={
          p
            ? `${p.assetTag ?? `All ${p.categoryName ?? ''}`} at ${p.siteCode} · last raised ${p.lastGeneratedAtUtc ? formatDateTime(p.lastGeneratedAtUtc) : 'never'}`
            : undefined
        }
        actions={
          p && (
            <Link className="button button--ghost" to={`/maintenance?search=${encodeURIComponent(p.name)}&includeClosed=true`}>
              Work raised by this plan
            </Link>
          )
        }
      />

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save the plan" />}

      <form className="card" onSubmit={handleSubmit} noValidate>
        <fieldset className="fieldset" disabled={!canManage}>
          <Field label="Name *" maxLength={200} value={form.name} onChange={set('name')} error={error?.fieldError('name')} />

          {!editing && (
            <div className="form-grid">
              <SelectField label="Site *" value={form.siteId} onChange={(e) => setForm((f) => ({ ...f, siteId: e.target.value, assetId: '' }))}>
                {sites.data?.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.code} — {s.name}
                  </option>
                ))}
              </SelectField>
              <SelectField label="Applies to" value={form.targetKind} onChange={set('targetKind')}>
                <option value="asset">One asset</option>
                <option value="category">Every asset in a category</option>
              </SelectField>
              {form.targetKind === 'asset' ? (
                <SelectField label="Asset *" value={form.assetId} onChange={set('assetId')} error={error?.fieldError('assetId')}>
                  <option value="">Choose an asset</option>
                  {assets.data?.items.map((a) => (
                    <option key={a.id} value={a.id}>
                      {a.assetTag} — {a.name}
                    </option>
                  ))}
                </SelectField>
              ) : (
                <SelectField label="Category *" value={form.categoryId} onChange={set('categoryId')} error={error?.fieldError('assetId')}>
                  <option value="">Choose a category</option>
                  {categories.data?.map((c) => (
                    <option key={c.id} value={c.id}>
                      {'  '.repeat(c.depth)}
                      {c.name}
                    </option>
                  ))}
                </SelectField>
              )}
            </div>
          )}

          <div className="form-grid">
            <Field label="Repeat every *" type="number" min="1" max="366" value={form.intervalValue} onChange={set('intervalValue')} />
            <SelectField label="Unit" value={form.intervalUnit} onChange={set('intervalUnit')}>
              {RECURRENCE_UNITS.map((u) => (
                <option key={u} value={u}>
                  {u.toLowerCase()}(s)
                </option>
              ))}
            </SelectField>
            <Field label="Next due *" type="date" value={form.nextDueOn} onChange={set('nextDueOn')} error={error?.fieldError('nextDueOn')} />
            <Field label="Raise this many days ahead" type="number" min="0" max="90" value={form.leadDays} onChange={set('leadDays')} />
            <SelectField label="Priority" value={form.priority} onChange={set('priority')}>
              {WORK_ORDER_PRIORITIES.map((pr) => (
                <option key={pr} value={pr}>
                  {pr}
                </option>
              ))}
            </SelectField>
            <Field label="Estimated minutes" type="number" min="1" value={form.estimatedMinutes} onChange={set('estimatedMinutes')} />
          </div>

          <TextAreaField label="Instructions" rows={3} maxLength={4000} value={form.instructions} onChange={set('instructions')} />
          <TextAreaField
            label="Checklist (one item per line)"
            rows={5}
            value={form.tasks}
            onChange={set('tasks')}
            error={error?.fieldError('tasks')}
          />

          {editing && (
            <CheckboxField
              label="Active"
              hint="A paused plan raises nothing until it is reactivated."
              checked={form.isActive}
              onChange={(isActive) => setForm((f) => ({ ...f, isActive }))}
            />
          )}

          {canManage && (
            <div className="button-row">
              <SubmitButton busy={busy} busyLabel="Saving…">
                {editing ? 'Save plan' : 'Create plan'}
              </SubmitButton>
            </div>
          )}
        </fieldset>
      </form>
    </div>
  )
}
