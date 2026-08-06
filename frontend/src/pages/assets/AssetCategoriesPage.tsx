import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { assetsApi } from '@/api/assets'
import { ApiError } from '@/api/errors'
import { CRITICALITIES } from '@/api/types'
import type { AssetCategory, AssetCriticality } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { CriticalityBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader, SelectField, blankToNull, numberOrNull } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/**
 * The estate-wide classification tree. Anyone who can read assets can see it; changing
 * it needs `assets.manage_categories`.
 */
export function AssetCategoriesPage() {
  const { hasPermission } = useAuth()
  const canManage = hasPermission(Permissions.assets.manageCategories)
  const [showInactive, setShowInactive] = useState(false)
  const categories = useResource(() => assetsApi.categories(showInactive), [showInactive])
  const [editingId, setEditingId] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  function saved(message: string) {
    setNotice(message)
    setEditingId(null)
    categories.reload()
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/assets">← Asset register</Link>
      </p>

      <PageHeader
        title="Asset categories"
        subtitle="Categories are shared across every site. A code and its place in the tree are fixed once created."
      />

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}

      {canManage && <CreateCategoryCard categories={categories.data ?? []} onSaved={saved} />}

      <section className="card card--flush">
        <div className="card__body card__body--row">
          <h2 className="card__title">Tree</h2>
          <CheckboxField label="Show inactive" checked={showInactive} onChange={setShowInactive} />
        </div>

        {categories.loading && !categories.data ? (
          <LoadingState />
        ) : categories.error ? (
          <div className="card__body">
            <ErrorState error={categories.error} />
          </div>
        ) : categories.data?.length === 0 ? (
          <div className="empty-state">No categories yet.</div>
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Category</th>
                  <th scope="col">Code</th>
                  <th scope="col">Default criticality</th>
                  <th scope="col">Expected life</th>
                  {canManage && <th scope="col" aria-label="Actions" />}
                </tr>
              </thead>
              <tbody>
                {categories.data?.map((category) =>
                  editingId === category.id ? (
                    <tr key={category.id}>
                      <td colSpan={canManage ? 5 : 4}>
                        <EditCategoryForm category={category} onCancel={() => setEditingId(null)} onSaved={saved} />
                      </td>
                    </tr>
                  ) : (
                    <tr key={category.id} className={category.isActive ? undefined : 'row--inactive'}>
                      <td style={{ paddingLeft: `${12 + category.depth * 20}px` }}>
                        {category.name} {!category.isActive && <Badge>Inactive</Badge>}
                      </td>
                      <td className="mono small">{category.path}</td>
                      <td>{category.defaultCriticality ? <CriticalityBadge criticality={category.defaultCriticality} /> : '—'}</td>
                      <td>{category.expectedLifeMonths ? `${category.expectedLifeMonths} months` : '—'}</td>
                      {canManage && (
                        <td className="table__actions">
                          <button type="button" className="link-button" onClick={() => setEditingId(category.id)}>
                            Edit
                          </button>
                        </td>
                      )}
                    </tr>
                  ),
                )}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  )
}

function CreateCategoryCard({ categories, onSaved }: { categories: AssetCategory[]; onSaved: (message: string) => void }) {
  const [form, setForm] = useState({ parentCategoryId: '', code: '', name: '', defaultCriticality: '', expectedLifeMonths: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await assetsApi.createCategory({
        parentCategoryId: form.parentCategoryId || null,
        code: form.code.trim(),
        name: form.name.trim(),
        defaultCriticality: (form.defaultCriticality || null) as AssetCriticality | null,
        expectedLifeMonths: numberOrNull(form.expectedLifeMonths),
      })
      setForm({ parentCategoryId: form.parentCategoryId, code: '', name: '', defaultCriticality: '', expectedLifeMonths: '' })
      onSaved(`Added ${created.path}.`)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The category could not be created.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card">
      <h2 className="card__title">Add a category</h2>
      {error && <ErrorState error={error} title="Could not add the category" />}
      <form onSubmit={handleSubmit} noValidate>
        <div className="form-grid">
          <SelectField
            label="Parent"
            value={form.parentCategoryId}
            onChange={(e) => setForm({ ...form, parentCategoryId: e.target.value })}
          >
            <option value="">None — a top-level category</option>
            {categories
              .filter((c) => c.isActive)
              .map((c) => (
                <option key={c.id} value={c.id}>
                  {'  '.repeat(c.depth)}
                  {c.name}
                </option>
              ))}
          </SelectField>
          <Field
            label="Code *"
            value={form.code}
            maxLength={32}
            onChange={(e) => setForm({ ...form, code: e.target.value })}
            hint="Short and stable, e.g. CHILLER."
            error={error?.fieldError('code')}
          />
          <Field
            label="Name *"
            value={form.name}
            maxLength={150}
            onChange={(e) => setForm({ ...form, name: e.target.value })}
            error={error?.fieldError('name')}
          />
          <SelectField
            label="Default criticality"
            value={form.defaultCriticality}
            onChange={(e) => setForm({ ...form, defaultCriticality: e.target.value })}
          >
            <option value="">None</option>
            {CRITICALITIES.map((c) => (
              <option key={c} value={c}>
                {c}
              </option>
            ))}
          </SelectField>
          <Field
            label="Expected life (months)"
            type="number"
            min="1"
            max="1200"
            value={form.expectedLifeMonths}
            onChange={(e) => setForm({ ...form, expectedLifeMonths: e.target.value })}
            error={error?.fieldError('expectedLifeMonths')}
          />
        </div>
        <SubmitButton busy={busy} busyLabel="Adding…">
          Add category
        </SubmitButton>
      </form>
    </section>
  )
}

function EditCategoryForm({
  category,
  onCancel,
  onSaved,
}: {
  category: AssetCategory
  onCancel: () => void
  onSaved: (message: string) => void
}) {
  const [form, setForm] = useState({
    name: category.name,
    description: category.description ?? '',
    defaultCriticality: category.defaultCriticality ?? '',
    expectedLifeMonths: category.expectedLifeMonths != null ? String(category.expectedLifeMonths) : '',
    isActive: category.isActive,
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await assetsApi.updateCategory(category.id, {
        name: form.name.trim(),
        description: blankToNull(form.description),
        defaultCriticality: (form.defaultCriticality || null) as AssetCriticality | null,
        expectedLifeMonths: numberOrNull(form.expectedLifeMonths),
        isActive: form.isActive,
      })
      onSaved(`Saved ${category.path}.`)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The category could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="inline-form" noValidate>
      <p className="mono small">{category.path}</p>
      {error && <ErrorState error={error} title="Could not save the category" />}
      <div className="form-grid">
        <Field label="Name" value={form.name} maxLength={150} onChange={(e) => setForm({ ...form, name: e.target.value })} error={error?.fieldError('name')} />
        <Field label="Description" value={form.description} maxLength={400} onChange={(e) => setForm({ ...form, description: e.target.value })} />
        <SelectField
          label="Default criticality"
          value={form.defaultCriticality}
          onChange={(e) => setForm({ ...form, defaultCriticality: e.target.value as AssetCriticality | '' })}
        >
          <option value="">None</option>
          {CRITICALITIES.map((c) => (
            <option key={c} value={c}>
              {c}
            </option>
          ))}
        </SelectField>
        <Field
          label="Expected life (months)"
          type="number"
          min="1"
          max="1200"
          value={form.expectedLifeMonths}
          onChange={(e) => setForm({ ...form, expectedLifeMonths: e.target.value })}
        />
      </div>
      <CheckboxField
        label="Active"
        hint="Inactive categories stay on existing assets but are not offered for new ones."
        checked={form.isActive}
        onChange={(isActive) => setForm({ ...form, isActive })}
      />
      <div className="button-row">
        <SubmitButton busy={busy} busyLabel="Saving…">
          Save
        </SubmitButton>
        <button type="button" className="button button--ghost" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  )
}
