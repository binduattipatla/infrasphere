import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { rolesApi } from '@/api/admin'
import { ApiError } from '@/api/errors'
import type { PermissionModule, RoleDetail } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { Badge, CheckboxField, ErrorState, LoadingState, PageHeader } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'

/** One role (`/admin/roles/:id`), or a new one (`/admin/roles/new`). */
export function RoleDetailPage() {
  const { id } = useParams()
  const isNew = id === undefined || id === 'new'
  const navigate = useNavigate()
  const { hasPermission } = useAuth()

  const role = useResource(() => (isNew ? Promise.resolve(null) : rolesApi.get(id!)), [id])
  const catalogue = useResource(() => rolesApi.permissions(), [])

  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [busy, setBusy] = useState<'details' | 'permissions' | 'delete' | null>(null)

  useEffect(() => {
    if (role.data) load(role.data)
  }, [role.data])

  function load(r: RoleDetail) {
    setName(r.name)
    setDescription(r.description ?? '')
    setSelected(new Set(r.permissions))
  }

  const canManage = hasPermission(Permissions.roles.manage)
  const canPermission = hasPermission(Permissions.roles.managePermissions) || (isNew && canManage)
  const isSystem = role.data?.isSystemRole === true

  async function run(kind: 'details' | 'permissions' | 'delete', action: () => Promise<void>) {
    setBusy(kind)
    setError(null)
    setNotice(null)
    try {
      await action()
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The change could not be saved.'))
    } finally {
      setBusy(null)
    }
  }

  function saveDetails(event: FormEvent) {
    event.preventDefault()
    void run('details', async () => {
      if (isNew) {
        const created = await rolesApi.create({ name: name.trim(), description: description.trim() || null, permissions: [...selected] })
        navigate(`/admin/roles/${created.id}`, { replace: true })
        return
      }
      const updated = await rolesApi.update(id!, { name: name.trim(), description: description.trim() || null })
      role.setData(updated)
      setNotice('Role saved.')
    })
  }

  function savePermissions() {
    void run('permissions', async () => {
      const updated = await rolesApi.setPermissions(id!, [...selected])
      role.setData(updated)
      setNotice('Permissions saved. Holders of this role pick up the change at their next sign-in or token refresh.')
    })
  }

  function remove() {
    if (!window.confirm(`Delete the role “${role.data?.name}”? This cannot be undone.`)) return
    void run('delete', async () => {
      await rolesApi.remove(id!)
      navigate('/admin/roles', { replace: true })
    })
  }

  function toggle(permission: string, checked: boolean) {
    setSelected((current) => {
      const next = new Set(current)
      if (checked) next.add(permission)
      else next.delete(permission)
      return next
    })
  }

  function toggleModule(module: PermissionModule, checked: boolean) {
    setSelected((current) => {
      const next = new Set(current)
      for (const p of module.permissions) {
        if (checked) next.add(p.name)
        else next.delete(p.name)
      }
      return next
    })
  }

  if (!isNew && role.loading && !role.data) return <LoadingState />
  if (!isNew && (role.error || !role.data)) return <ErrorState error={role.error} title="Could not load this role" />

  const changed = role.data
    ? role.data.permissions.length !== selected.size || role.data.permissions.some((p) => !selected.has(p))
    : false

  return (
    <div className="stack">
      <p className="small">
        <Link to="/admin/roles">← Roles</Link>
      </p>

      <PageHeader
        title={isNew ? 'New role' : role.data!.name}
        subtitle={
          isNew ? undefined : (
            <span className="badge-row">
              {isSystem && <Badge tone="info">Built in</Badge>}
              <span>
                {role.data!.userCount} {role.data!.userCount === 1 ? 'user' : 'users'}
              </span>
            </span>
          )
        }
        actions={
          !isNew &&
          canManage &&
          !isSystem && (
            <button type="button" className="button button--danger" onClick={remove} disabled={busy !== null}>
              Delete role
            </button>
          )
        }
      />

      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save" />}

      {canManage && (
        <form className="card" onSubmit={saveDetails} noValidate>
          <h2 className="card__title">Details</h2>
          {isSystem && <p className="muted">Built-in roles cannot be renamed, but their permissions can be changed.</p>}
          <Field
            label="Name *"
            value={name}
            maxLength={100}
            disabled={isSystem}
            onChange={(e) => setName(e.target.value)}
            error={error?.fieldError('name')}
          />
          <Field
            label="Description"
            value={description}
            maxLength={400}
            disabled={isSystem}
            onChange={(e) => setDescription(e.target.value)}
          />
          {!isSystem && (
            <SubmitButton busy={busy === 'details'} busyLabel="Saving…">
              {isNew ? 'Create role' : 'Save details'}
            </SubmitButton>
          )}
        </form>
      )}

      <section className="card">
        <div className="card__body--row">
          <h2 className="card__title">Permissions</h2>
          <span className="muted small">{selected.size} selected</span>
        </div>
        {isNew && <p className="muted">These are granted when the role is created.</p>}
        {catalogue.loading && !catalogue.data ? (
          <LoadingState />
        ) : catalogue.error ? (
          <ErrorState error={catalogue.error} />
        ) : (
          <div className="permission-grid">
            {catalogue.data?.map((module) => {
              const all = module.permissions.every((p) => selected.has(p.name))
              return (
                <fieldset key={module.module} className="permission-group fieldset">
                  <legend className="permission-group__title">
                    <CheckboxField
                      label={module.module}
                      checked={all}
                      disabled={!canPermission}
                      onChange={(checked) => toggleModule(module, checked)}
                    />
                  </legend>
                  {module.permissions.map((p) => (
                    <CheckboxField
                      key={p.name}
                      label={<code>{p.name}</code>}
                      hint={p.description}
                      checked={selected.has(p.name)}
                      disabled={!canPermission}
                      onChange={(checked) => toggle(p.name, checked)}
                    />
                  ))}
                </fieldset>
              )
            })}
          </div>
        )}
        {!isNew && hasPermission(Permissions.roles.managePermissions) && (
          <div className="button-row">
            <button
              type="button"
              className="button button--primary"
              onClick={savePermissions}
              disabled={!changed || busy !== null}
            >
              {busy === 'permissions' ? 'Saving…' : 'Save permissions'}
            </button>
            {changed && (
              <button type="button" className="button button--ghost" onClick={() => role.data && load(role.data)}>
                Discard changes
              </button>
            )}
          </div>
        )}
      </section>
    </div>
  )
}
