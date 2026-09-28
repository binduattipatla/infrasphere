import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { ApiError } from '@/api/errors'
import { helpdeskApi } from '@/api/helpdesk'
import { WORK_ORDER_PRIORITIES } from '@/api/types'
import type { RequestCategory, SlaPolicy, WorkOrderPriority } from '@/api/types'
import { PriorityBadge } from '@/components/AssetBadges'
import { Field, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, SelectField } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

function hours(m: number): string {
  return m % 1440 === 0 ? `${m / 1440} d` : m % 60 === 0 ? `${m / 60} h` : `${m} min`
}

/** Request categories and SLA policies. Needs `helpdesk.manage_sla`. */
export function HelpdeskSettingsPage() {
  const categories = useResource(() => helpdeskApi.categories(true), [])
  const policies = useResource(() => helpdeskApi.policies(), [])

  return (
    <div className="stack">
      <p className="small">
        <Link to="/helpdesk">← Helpdesk</Link>
      </p>
      <PageHeader
        title="Categories and SLAs"
        subtitle="A ticket takes its category's policy for its priority, or the estate-wide default. Changing a policy does not move tickets already raised."
      />

      <CategoriesCard categories={categories.data} loading={categories.loading} error={categories.error} onChanged={() => categories.reload()} />
      <PoliciesCard
        policies={policies.data}
        categories={categories.data ?? []}
        loading={policies.loading}
        error={policies.error}
        onChanged={() => policies.reload()}
      />
    </div>
  )
}

const EMPTY_CATEGORY = { code: '', name: '', description: '', defaultPriority: 'Medium' as WorkOrderPriority, isActive: true }

function CategoriesCard({
  categories,
  loading,
  error: loadError,
  onChanged,
}: {
  categories: RequestCategory[] | null
  loading: boolean
  error: unknown
  onChanged: () => void
}) {
  const [editing, setEditing] = useState<RequestCategory | 'new' | null>(null)
  const [form, setForm] = useState(EMPTY_CATEGORY)
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  function open(category: RequestCategory | 'new') {
    setEditing(category)
    setError(null)
    setForm(category === 'new' ? EMPTY_CATEGORY : { ...category, description: category.description ?? '' })
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    const body = { ...form, code: form.code.trim(), name: form.name.trim(), description: form.description.trim() || undefined }
    try {
      if (editing === 'new') await helpdeskApi.createCategory(body)
      else if (editing) await helpdeskApi.updateCategory(editing.id, body)
      setEditing(null)
      onChanged()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The category could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">Categories</h2>
        {editing === null && (
          <button type="button" className="button button--ghost" onClick={() => open('new')}>
            Add category
          </button>
        )}
      </div>

      {editing !== null && (
        <form onSubmit={submit} className="inline-form" noValidate>
          {error && <ErrorState error={error} title="Could not save the category" />}
          <div className="form-grid">
            <Field label="Code *" maxLength={32} value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} error={error?.fieldError('code')} />
            <Field label="Name *" maxLength={150} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} error={error?.fieldError('name')} />
            <Field label="Description" maxLength={400} value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
            <SelectField label="Default priority" value={form.defaultPriority} onChange={(e) => setForm({ ...form, defaultPriority: e.target.value as WorkOrderPriority })}>
              {WORK_ORDER_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p}
                </option>
              ))}
            </SelectField>
          </div>
          <CheckboxField label="Offered to requesters" checked={form.isActive} onChange={(isActive) => setForm({ ...form, isActive })} />
          <div className="button-row">
            <SubmitButton busy={busy} busyLabel="Saving…">
              Save
            </SubmitButton>
            <button type="button" className="button button--ghost" onClick={() => setEditing(null)}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {loading && !categories ? (
        <LoadingState />
      ) : loadError ? (
        <ErrorState error={loadError} />
      ) : (
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Category</th>
                <th scope="col">Code</th>
                <th scope="col">Default priority</th>
                <th scope="col" aria-label="Actions" />
              </tr>
            </thead>
            <tbody>
              {categories?.map((c) => (
                <tr key={c.id} className={c.isActive ? undefined : 'row--inactive'}>
                  <td>
                    {c.name} {!c.isActive && <Badge>Inactive</Badge>}
                  </td>
                  <td className="mono small">{c.code}</td>
                  <td>
                    <PriorityBadge priority={c.defaultPriority} />
                  </td>
                  <td className="table__actions">
                    <button type="button" className="link-button" onClick={() => open(c)}>
                      Edit
                    </button>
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

function PoliciesCard({
  policies,
  categories,
  loading,
  error: loadError,
  onChanged,
}: {
  policies: SlaPolicy[] | null
  categories: RequestCategory[]
  loading: boolean
  error: unknown
  onChanged: () => void
}) {
  const [editing, setEditing] = useState<SlaPolicy | 'new' | null>(null)
  const [form, setForm] = useState({ categoryId: '', priority: 'Medium' as WorkOrderPriority, response: '4', resolution: '72' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  function open(policy: SlaPolicy | 'new') {
    setEditing(policy)
    setError(null)
    setForm(
      policy === 'new'
        ? { categoryId: '', priority: 'Medium', response: '4', resolution: '72' }
        : { categoryId: policy.categoryId ?? '', priority: policy.priority, response: String(policy.responseMinutes / 60), resolution: String(policy.resolutionMinutes / 60) },
    )
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    const body = {
      categoryId: form.categoryId || undefined,
      priority: form.priority,
      responseMinutes: Math.round(Number(form.response) * 60),
      resolutionMinutes: Math.round(Number(form.resolution) * 60),
    }
    try {
      if (editing === 'new') await helpdeskApi.createPolicy(body)
      else if (editing) await helpdeskApi.updatePolicy(editing.id, body)
      setEditing(null)
      onChanged()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The policy could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  async function remove(policy: SlaPolicy) {
    if (!window.confirm('Delete this SLA policy? Tickets already raised keep their targets.')) return
    try {
      await helpdeskApi.deletePolicy(policy.id)
      onChanged()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The policy could not be deleted.'))
    }
  }

  return (
    <section className="card">
      <div className="card__body--row">
        <h2 className="card__title">SLA policies</h2>
        {editing === null && (
          <button type="button" className="button button--ghost" onClick={() => open('new')}>
            Add policy
          </button>
        )}
      </div>

      {error && editing === null && <ErrorState error={error} />}

      {editing !== null && (
        <form onSubmit={submit} className="inline-form" noValidate>
          {error && <ErrorState error={error} title="Could not save the policy" />}
          <div className="form-grid">
            <SelectField label="Category" value={form.categoryId} onChange={(e) => setForm({ ...form, categoryId: e.target.value })}>
              <option value="">All categories (default)</option>
              {categories.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </SelectField>
            <SelectField label="Priority" value={form.priority} onChange={(e) => setForm({ ...form, priority: e.target.value as WorkOrderPriority })}>
              {WORK_ORDER_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p}
                </option>
              ))}
            </SelectField>
            <Field label="Respond within (hours)" type="number" min="0.25" step="0.25" value={form.response} onChange={(e) => setForm({ ...form, response: e.target.value })} />
            <Field
              label="Resolve within (hours)"
              type="number"
              min="0.25"
              step="0.25"
              value={form.resolution}
              onChange={(e) => setForm({ ...form, resolution: e.target.value })}
              error={error?.fieldError('resolutionMinutes')}
            />
          </div>
          <div className="button-row">
            <SubmitButton busy={busy} busyLabel="Saving…">
              Save
            </SubmitButton>
            <button type="button" className="button button--ghost" onClick={() => setEditing(null)}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {loading && !policies ? (
        <LoadingState />
      ) : loadError ? (
        <ErrorState error={loadError} />
      ) : (
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Category</th>
                <th scope="col">Priority</th>
                <th scope="col">Respond within</th>
                <th scope="col">Resolve within</th>
                <th scope="col" aria-label="Actions" />
              </tr>
            </thead>
            <tbody>
              {policies?.map((p) => (
                <tr key={p.id}>
                  <td>{p.categoryName ?? <em>All categories</em>}</td>
                  <td>
                    <PriorityBadge priority={p.priority} />
                  </td>
                  <td>{hours(p.responseMinutes)}</td>
                  <td>{hours(p.resolutionMinutes)}</td>
                  <td className="table__actions">
                    <button type="button" className="link-button" onClick={() => open(p)}>
                      Edit
                    </button>{' '}
                    ·{' '}
                    <button type="button" className="link-button" onClick={() => void remove(p)}>
                      Delete
                    </button>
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
