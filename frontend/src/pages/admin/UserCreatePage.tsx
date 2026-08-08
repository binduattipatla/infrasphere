import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { rolesApi, usersApi } from '@/api/admin'
import { ApiError } from '@/api/errors'
import { Permissions } from '@/auth/permissions'
import { useAuth } from '@/auth/useAuth'
import { Field, SubmitButton } from '@/components/Form'
import { PasswordRequirements } from '@/components/PasswordRequirements'
import { CheckboxField, ErrorState, PageHeader } from '@/components/Ui'
import { useResource } from '@/hooks/useResource'
import { EMPTY_PROFILE, UserProfileInputs, toProfileFields } from './UserProfileFields'
import type { ProfileFormState } from './UserProfileFields'

/**
 * Creates an account on someone's behalf.
 *
 * Leaving the password blank is the better choice: the account then cannot be signed into
 * until its owner sets their own password through "Forgot password", so the administrator
 * never knows it.
 */
export function UserCreatePage() {
  const navigate = useNavigate()
  const { hasPermission } = useAuth()
  const canAssignRoles = hasPermission(Permissions.users.assignRoles) && hasPermission(Permissions.roles.read)
  const roles = useResource(() => (canAssignRoles ? rolesApi.list() : Promise.resolve([])), [canAssignRoles])

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [profile, setProfile] = useState<ProfileFormState>(EMPTY_PROFILE)
  const [selectedRoles, setSelectedRoles] = useState<string[]>([])
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const created = await usersApi.create({
        ...toProfileFields(profile),
        email: email.trim(),
        password: password || null,
        roles: selectedRoles,
      })
      navigate(`/admin/users/${created.id}`)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'The account could not be created.'))
      setBusy(false)
    }
  }

  return (
    <div className="stack">
      <p className="small">
        <Link to="/admin/users">← Users</Link>
      </p>
      <PageHeader title="New user" />

      {error && <ErrorState error={error} title="Could not create the account" />}

      <form className="card" onSubmit={handleSubmit} noValidate>
        <h2 className="section-label">Sign-in</h2>
        <div className="form-grid">
          <Field
            label="Email *"
            type="email"
            autoComplete="off"
            maxLength={256}
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            error={error?.fieldError('email')}
          />
          <Field
            label="Initial password"
            type="password"
            autoComplete="new-password"
            maxLength={128}
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            hint="Optional. Leave blank and the user sets their own through “Forgot password”."
            error={error?.fieldError('password')}
          />
        </div>
        {password.length > 0 && <PasswordRequirements password={password} />}

        <h2 className="section-label">Profile and sites</h2>
        <UserProfileInputs form={profile} setForm={setProfile} error={error} />

        {canAssignRoles && (
          <>
            <h2 className="section-label">Roles</h2>
            <div className="checkbox-grid">
              {roles.data?.map((role) => (
                <CheckboxField
                  key={role.id}
                  label={role.name}
                  hint={role.description}
                  checked={selectedRoles.includes(role.name)}
                  onChange={(checked) =>
                    setSelectedRoles((current) => (checked ? [...current, role.name] : current.filter((r) => r !== role.name)))
                  }
                />
              ))}
            </div>
          </>
        )}

        <div className="button-row">
          <SubmitButton busy={busy} busyLabel="Creating…">
            Create account
          </SubmitButton>
          <Link className="button button--ghost" to="/admin/users">
            Cancel
          </Link>
        </div>
      </form>
    </div>
  )
}
