import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { rolesApi, usersApi } from '@/api/admin'
import { ApiError } from '@/api/errors'
import { USER_STATUSES } from '@/api/types'
import type { UserDetail, UserStatus } from '@/api/types'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { UserStatusBadge } from '@/components/AssetBadges'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { CheckboxField, ErrorState, LoadingState, PageHeader, SelectField, formatDateTime, humanize } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'
import { UserProfileInputs, toProfileFields } from './UserProfileFields'
import type { ProfileFormState } from './UserProfileFields'

function toProfileForm(user: UserDetail): ProfileFormState {
  return {
    firstName: user.firstName,
    lastName: user.lastName,
    phoneNumber: user.phoneNumber ?? '',
    jobTitle: user.jobTitle ?? '',
    employeeNumber: user.employeeNumber ?? '',
    primarySiteId: user.primarySiteId ?? '',
    siteIds: user.sites.map((s) => s.id).filter((id) => id !== user.primarySiteId),
  }
}

export function UserDetailPage() {
  const { id = '' } = useParams()
  const { user: me, hasPermission } = useAuth()
  const user = useResource(() => usersApi.get(id), [id])

  if (user.loading && !user.data) return <LoadingState />
  if (user.error || !user.data) return <ErrorState error={user.error} title="Could not load this user" />

  const u = user.data
  const isSelf = me?.id === u.id

  return (
    <div className="stack">
      <p className="small">
        <Link to="/admin/users">← Users</Link>
      </p>

      <PageHeader
        title={u.fullName || u.email}
        subtitle={
          <span className="badge-row">
            <UserStatusBadge status={u.status} />
            <span>{u.email}</span>
          </span>
        }
      />

      <section className="card">
        <dl className="detail-grid">
          <div>
            <dt>Last sign-in</dt>
            <dd>{u.lastLoginAtUtc ? formatDateTime(u.lastLoginAtUtc) : 'Never'}</dd>
          </div>
          <div>
            <dt>Created</dt>
            <dd>{formatDateTime(u.createdAtUtc)}</dd>
          </div>
          <div>
            <dt>Sites</dt>
            <dd>{u.sites.length > 0 ? u.sites.map((s) => s.code).join(', ') : 'None'}</dd>
          </div>
          <div>
            <dt>Locked out until</dt>
            <dd>{u.lockoutEndUtc ? formatDateTime(u.lockoutEndUtc) : '—'}</dd>
          </div>
        </dl>
      </section>

      {hasPermission(Permissions.users.update) && <ProfileCard user={u} onSaved={user.setData} />}

      {hasPermission(Permissions.users.assignRoles) && hasPermission(Permissions.roles.read) ? (
        <RolesCard user={u} isSelf={isSelf} onSaved={user.setData} />
      ) : (
        <section className="card">
          <h2 className="card__title">Roles</h2>
          <p>{u.roles.length > 0 ? u.roles.join(', ') : 'None assigned'}</p>
        </section>
      )}

      {hasPermission(Permissions.users.deactivate) && <StatusCard user={u} isSelf={isSelf} onSaved={user.setData} />}

      <section className="card">
        <h2 className="card__title">Effective permissions</h2>
        <p className="muted">The union of every role above. The API checks each one independently.</p>
        <ul className="tag-list">
          {u.permissions.map((p) => (
            <li key={p}>
              <code>{p}</code>
            </li>
          ))}
        </ul>
      </section>
    </div>
  )
}

function useSave<T>(save: () => Promise<T>, onSaved: (value: T) => void, successMessage: string) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      onSaved(await save())
      setNotice(successMessage)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The change could not be saved.'))
    } finally {
      setBusy(false)
    }
  }

  return { busy, error, notice, submit }
}

function ProfileCard({ user, onSaved }: { user: UserDetail; onSaved: (user: UserDetail) => void }) {
  const [form, setForm] = useState<ProfileFormState>(toProfileForm(user))
  useEffect(() => setForm(toProfileForm(user)), [user])
  const { busy, error, notice, submit } = useSave(() => usersApi.update(user.id, toProfileFields(form)), onSaved, 'Profile saved.')

  return (
    <section className="card">
      <h2 className="card__title">Profile and sites</h2>
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not save the profile" />}
      <form onSubmit={submit} noValidate>
        <UserProfileInputs form={form} setForm={setForm} error={error} />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Save profile
        </SubmitButton>
      </form>
    </section>
  )
}

function RolesCard({ user, isSelf, onSaved }: { user: UserDetail; isSelf: boolean; onSaved: (user: UserDetail) => void }) {
  const roles = useResource(() => rolesApi.list(), [])
  const [selected, setSelected] = useState<string[]>(user.roles)
  useEffect(() => setSelected(user.roles), [user])
  const { busy, error, notice, submit } = useSave(() => usersApi.setRoles(user.id, selected), onSaved, 'Roles updated. The change applies at their next request.')

  return (
    <section className="card">
      <h2 className="card__title">Roles</h2>
      {isSelf && (
        <Alert tone="info">
          <p>You cannot change your own roles. Privilege changes go through a second administrator.</p>
        </Alert>
      )}
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not change the roles" />}
      <form onSubmit={submit}>
        <div className="checkbox-grid">
          {roles.data?.map((role) => (
            <CheckboxField
              key={role.id}
              label={role.name}
              hint={role.description}
              disabled={isSelf}
              checked={selected.includes(role.name)}
              onChange={(checked) => setSelected((current) => (checked ? [...current, role.name] : current.filter((r) => r !== role.name)))}
            />
          ))}
        </div>
        {!isSelf && (
          <SubmitButton busy={busy} busyLabel="Saving…">
            Save roles
          </SubmitButton>
        )}
      </form>
    </section>
  )
}

function StatusCard({ user, isSelf, onSaved }: { user: UserDetail; isSelf: boolean; onSaved: (user: UserDetail) => void }) {
  const [status, setStatus] = useState<UserStatus>(user.status)
  const [reason, setReason] = useState('')
  useEffect(() => setStatus(user.status), [user])
  const { busy, error, notice, submit } = useSave(
    () => usersApi.setStatus(user.id, status, reason.trim() || undefined),
    onSaved,
    'Status changed.',
  )

  if (isSelf) return null

  return (
    <section className="card">
      <h2 className="card__title">Account status</h2>
      <p className="muted">Suspending or deactivating signs the user out of every session at their next request.</p>
      {notice && (
        <Alert tone="success">
          <p>{notice}</p>
        </Alert>
      )}
      {error && <ErrorState error={error} title="Could not change the status" />}
      <form onSubmit={submit} className="form-narrow">
        <SelectField label="Status" value={status} onChange={(e) => setStatus(e.target.value as UserStatus)}>
          {USER_STATUSES.map((s) => (
            <option key={s} value={s}>
              {humanize(s)}
            </option>
          ))}
        </SelectField>
        <Field label="Reason" maxLength={400} value={reason} onChange={(e) => setReason(e.target.value)} />
        <SubmitButton busy={busy} busyLabel="Saving…">
          Change status
        </SubmitButton>
      </form>
    </section>
  )
}
