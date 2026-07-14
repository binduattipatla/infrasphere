import { useState } from 'react'
import type { FormEvent } from 'react'
import { authApi } from '@/api/auth'
import { ApiError } from '@/api/errors'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { PasswordRequirements } from '@/components/PasswordRequirements'

/**
 * The landing page for a signed-in user.
 *
 * Sprint 1 has no operational modules yet, so this shows what the session actually
 * resolved to — identity, roles, and the effective permission set. That makes the RBAC
 * work visible and testable by hand: sign in as a technician and as a facility manager and
 * the difference is on the screen.
 */
export function OverviewPage() {
  const { user } = useAuth()

  if (!user) return null

  const byModule = groupByModule(user.permissions)

  return (
    <div className="stack">
      <section className="card">
        <h1 className="card__title">Welcome, {user.firstName}</h1>
        <p className="muted">
          {user.jobTitle ? `${user.jobTitle} · ` : ''}
          {user.primarySiteName ?? 'No primary site assigned'}
        </p>

        <dl className="detail-grid">
          <div>
            <dt>Email</dt>
            <dd>{user.email}</dd>
          </div>
          <div>
            <dt>Status</dt>
            <dd>{user.status}</dd>
          </div>
          <div>
            <dt>Last signed in</dt>
            <dd>{user.lastLoginAtUtc ? new Date(user.lastLoginAtUtc).toLocaleString() : 'This is your first sign-in'}</dd>
          </div>
          <div>
            <dt>Roles</dt>
            <dd>{user.roles.length > 0 ? user.roles.join(', ') : 'None assigned'}</dd>
          </div>
        </dl>
      </section>

      <section className="card">
        <h2 className="card__title">What you can do</h2>
        <p className="muted">
          Resolved from your roles. The API checks each of these independently on every
          request.
        </p>

        {byModule.length === 0 ? (
          <p className="muted">No permissions yet. An administrator needs to assign you a role.</p>
        ) : (
          <div className="permission-grid">
            {byModule.map(({ module, permissions }) => (
              <div key={module} className="permission-group">
                <h3 className="permission-group__title">{module}</h3>
                <ul className="permission-list">
                  {permissions.map((permission) => (
                    <li key={permission}>
                      <code>{permission}</code>
                    </li>
                  ))}
                </ul>
              </div>
            ))}
          </div>
        )}
      </section>

      <ChangePasswordCard />
    </div>
  )
}

function ChangePasswordCard() {
  const [form, setForm] = useState({ currentPassword: '', newPassword: '', confirmPassword: '' })
  const [error, setError] = useState<ApiError | null>(null)
  const [success, setSuccess] = useState<string | null>(null)
  const [mismatch, setMismatch] = useState(false)
  const [busy, setBusy] = useState(false)

  function update(field: keyof typeof form) {
    return (event: { target: { value: string } }) => setForm((c) => ({ ...c, [field]: event.target.value }))
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setSuccess(null)
    setMismatch(false)

    if (form.newPassword !== form.confirmPassword) {
      setMismatch(true)
      return
    }

    setBusy(true)

    try {
      const result = await authApi.changePassword(form)
      setSuccess(result.message)
      setForm({ currentPassword: '', newPassword: '', confirmPassword: '' })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Could not change your password.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="card card--narrow">
      <h2 className="card__title">Change your password</h2>

      {success && (
        <Alert tone="success">
          <p>{success}</p>
        </Alert>
      )}

      {error && (
        <Alert tone="error" title="Could not change your password">
          <p>{error.message}</p>
        </Alert>
      )}

      <form onSubmit={handleSubmit} noValidate>
        <Field
          label="Current password"
          type="password"
          name="currentPassword"
          autoComplete="current-password"
          required
          value={form.currentPassword}
          onChange={update('currentPassword')}
          error={error?.fieldError('currentPassword')}
        />

        <Field
          label="New password"
          type="password"
          name="newPassword"
          autoComplete="new-password"
          required
          value={form.newPassword}
          onChange={update('newPassword')}
          error={error?.fieldError('newPassword')}
        />

        {form.newPassword.length > 0 && <PasswordRequirements password={form.newPassword} />}

        <Field
          label="Confirm new password"
          type="password"
          name="confirmPassword"
          autoComplete="new-password"
          required
          value={form.confirmPassword}
          onChange={update('confirmPassword')}
          error={mismatch ? 'The passwords do not match.' : undefined}
        />

        <SubmitButton busy={busy} busyLabel="Updating…">
          Change password
        </SubmitButton>

        <p className="muted small">Your other devices will be signed out.</p>
      </form>
    </section>
  )
}

/** Groups `module.action` names by their module half, for display. */
function groupByModule(permissions: string[]): Array<{ module: string; permissions: string[] }> {
  const groups = new Map<string, string[]>()

  for (const permission of permissions) {
    const module = permission.split('.')[0] ?? 'other'
    const existing = groups.get(module)
    if (existing) {
      existing.push(permission)
    } else {
      groups.set(module, [permission])
    }
  }

  return [...groups.entries()]
    .map(([module, list]) => ({ module, permissions: list.sort() }))
    .sort((a, b) => a.module.localeCompare(b.module))
}
