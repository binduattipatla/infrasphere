import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import { ApiError, ErrorCodes } from '@/api/errors'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'

interface LocationState {
  from?: { pathname: string }
  /** Set by the registration and reset pages so the user lands here with context. */
  notice?: string
}

export function LoginPage() {
  const { login } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const state = location.state as LocationState | null

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setBusy(true)

    try {
      await login({ email: email.trim(), password })
      // Send them where they were originally headed, if a protected route bounced them.
      navigate(state?.from?.pathname ?? '/', { replace: true })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Sign-in failed. Please try again.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <h1 className="card__title">Sign in</h1>
      <p className="muted">Use your InfraSphere account.</p>

      {state?.notice && (
        <Alert tone="success">
          <p>{state.notice}</p>
        </Alert>
      )}

      {error && (
        <Alert tone="error" title={titleFor(error)}>
          <p>{error.message}</p>
          {/* The API gives one answer for a wrong password, an unknown address and a
              locked account, so the hint that helps with all three goes on that answer. */}
          {error.code === ErrorCodes.invalidCredentials && (
            <p className="small">
              Several failed attempts lock an account for a short while. You can{' '}
              <Link to="/forgot-password">reset your password</Link> to get back in sooner.
            </p>
          )}
        </Alert>
      )}

      <form onSubmit={handleSubmit} noValidate>
        <Field
          label="Email address"
          type="email"
          name="email"
          autoComplete="username"
          required
          autoFocus
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          error={error?.fieldError('email')}
        />

        <Field
          label="Password"
          type="password"
          name="password"
          autoComplete="current-password"
          required
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          error={error?.fieldError('password')}
        />

        <div className="form-row form-row--between">
          <Link className="link small" to="/forgot-password">
            Forgot your password?
          </Link>
        </div>

        <SubmitButton busy={busy} busyLabel="Signing in…">
          Sign in
        </SubmitButton>
      </form>

      <p className="muted small form-footer">
        No account yet? <Link to="/register">Create one</Link>
      </p>
    </>
  )
}

function titleFor(error: ApiError): string {
  switch (error.code) {
    case ErrorCodes.accountNotActive:
      return 'Account not active'
    case ErrorCodes.emailNotConfirmed:
      return 'Email not confirmed'
    default:
      return 'Could not sign you in'
  }
}
