import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { authApi } from '@/api/auth'
import { ApiError } from '@/api/errors'
import { Alert, Field, SubmitButton } from '@/components/Form'

export function ForgotPasswordPage() {
  const [email, setEmail] = useState('')
  const [sentMessage, setSentMessage] = useState<string | null>(null)
  const [error, setError] = useState<ApiError | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setBusy(true)

    try {
      const result = await authApi.forgotPassword({ email: email.trim() })
      // The API returns the same message whether or not the address is registered, and
      // this page shows exactly what it was given — anything more specific here would
      // undo the server's care and turn the page into a membership oracle.
      setSentMessage(result.message)
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Could not send the reset link.'))
    } finally {
      setBusy(false)
    }
  }

  if (sentMessage) {
    return (
      <>
        <h1 className="card__title">Check your email</h1>

        <Alert tone="success">
          <p>{sentMessage}</p>
        </Alert>

        <p className="muted small">
          The link is valid for 30 minutes and can be used once. If it does not arrive, check your
          spam folder, then{' '}
          <button type="button" className="link-button" onClick={() => setSentMessage(null)}>
            try a different address
          </button>
          .
        </p>

        <p className="muted small form-footer">
          <Link to="/login">Back to sign in</Link>
        </p>
      </>
    )
  }

  return (
    <>
      <h1 className="card__title">Reset your password</h1>
      <p className="muted">Enter your work email address and we will send you a link.</p>

      {error && (
        <Alert tone="error" title="Could not send the link">
          <p>{error.message}</p>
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

        <SubmitButton busy={busy} busyLabel="Sending…">
          Send reset link
        </SubmitButton>
      </form>

      <p className="muted small form-footer">
        Remembered it? <Link to="/login">Sign in</Link>
      </p>
    </>
  )
}
