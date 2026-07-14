import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { ApiError, ErrorCodes } from '@/api/errors'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { PasswordRequirements, passwordMeetsPolicy } from '@/components/PasswordRequirements'

export function ResetPasswordPage() {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()

  // The token arrives in the link the API emailed:
  // {FrontendBaseUrl}/reset-password?token=…
  const token = searchParams.get('token') ?? ''

  const [password, setPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [mismatch, setMismatch] = useState(false)
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  const acceptable = passwordMeetsPolicy(password)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setMismatch(false)

    if (password !== confirmPassword) {
      setMismatch(true)
      return
    }

    setBusy(true)

    try {
      const result = await authApi.resetPassword({ token, newPassword: password, confirmPassword })
      // Every session was revoked server-side, so there is nothing to sign in with here —
      // send them to the sign-in page with the confirmation.
      navigate('/login', { replace: true, state: { notice: result.message } })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Could not reset your password.'))
    } finally {
      setBusy(false)
    }
  }

  if (!token) {
    return (
      <>
        <h1 className="card__title">Link not valid</h1>
        <Alert tone="error" title="No reset token">
          <p>This page needs the link from your password reset email.</p>
        </Alert>
        <p className="muted small form-footer">
          <Link to="/forgot-password">Request a new link</Link>
        </p>
      </>
    )
  }

  const tokenRejected = error?.code === ErrorCodes.invalidResetToken

  return (
    <>
      <h1 className="card__title">Choose a new password</h1>
      <p className="muted">You will be signed out everywhere and can sign in again with the new password.</p>

      {error && (
        <Alert tone="error" title={tokenRejected ? 'This link has expired' : 'Could not reset your password'}>
          <p>{error.message}</p>
          {tokenRejected && (
            <p className="small">
              <Link to="/forgot-password">Request a new link</Link>
            </p>
          )}
        </Alert>
      )}

      <form onSubmit={handleSubmit} noValidate>
        <Field
          label="New password"
          type="password"
          name="newPassword"
          autoComplete="new-password"
          required
          autoFocus
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          error={error?.fieldError('newPassword')}
        />

        {password.length > 0 && <PasswordRequirements password={password} />}

        <Field
          label="Confirm new password"
          type="password"
          name="confirmPassword"
          autoComplete="new-password"
          required
          value={confirmPassword}
          onChange={(e) => setConfirmPassword(e.target.value)}
          error={mismatch ? 'The passwords do not match.' : error?.fieldError('confirmPassword')}
        />

        <SubmitButton busy={busy} busyLabel="Updating…">
          Set new password
        </SubmitButton>

        {!acceptable && password.length > 0 && (
          <p className="muted small">Meet every requirement above to continue.</p>
        )}
      </form>

      <p className="muted small form-footer">
        <Link to="/login">Back to sign in</Link>
      </p>
    </>
  )
}
