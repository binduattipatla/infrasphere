import { useState } from 'react'
import type { FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { ApiError, ErrorCodes } from '@/api/errors'
import { useAuth } from '@/auth/useAuth'
import { Alert, Field, SubmitButton } from '@/components/Form'
import { PasswordRequirements, passwordMeetsPolicy } from '@/components/PasswordRequirements'

export function RegisterPage() {
  const { register } = useAuth()
  const navigate = useNavigate()

  const [form, setForm] = useState({
    firstName: '',
    lastName: '',
    email: '',
    jobTitle: '',
    password: '',
    confirmPassword: '',
  })
  const [error, setError] = useState<ApiError | null>(null)
  const [mismatch, setMismatch] = useState(false)
  const [busy, setBusy] = useState(false)

  function update(field: keyof typeof form) {
    return (event: { target: { value: string } }) => {
      setForm((current) => ({ ...current, [field]: event.target.value }))
    }
  }

  const passwordAcceptable = passwordMeetsPolicy(form.password, form.email)
  const passwordsMatch = form.password === form.confirmPassword

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    setMismatch(false)

    // Catch the mismatch here rather than spending a round trip on it.
    if (!passwordsMatch) {
      setMismatch(true)
      return
    }

    setBusy(true)

    try {
      const result = await register({
        email: form.email.trim(),
        password: form.password,
        confirmPassword: form.confirmPassword,
        firstName: form.firstName.trim(),
        lastName: form.lastName.trim(),
        ...(form.jobTitle.trim() ? { jobTitle: form.jobTitle.trim() } : {}),
      })

      if (result.requiresEmailConfirmation) {
        navigate('/login', { replace: true, state: { notice: result.message } })
        return
      }

      // register() already applied the session, so this lands on the signed-in shell.
      navigate('/', { replace: true })
    } catch (cause) {
      setError(cause instanceof ApiError ? cause : new ApiError(0, null, 'Registration failed. Please try again.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <h1 className="card__title">Create your account</h1>
      <p className="muted">You will start with permission to raise and track service requests.</p>

      {error && (
        <Alert tone="error" title={error.code === ErrorCodes.emailAlreadyInUse ? 'That address is already registered' : 'Could not create your account'}>
          <p>{error.message}</p>
          {error.code === ErrorCodes.emailAlreadyInUse && (
            <p className="small">
              <Link to="/login">Sign in instead</Link>, or{' '}
              <Link to="/forgot-password">reset your password</Link>.
            </p>
          )}
          {error.code === ErrorCodes.passwordPolicy && error.allFieldErrors().length > 0 && (
            <ul className="small">
              {error.allFieldErrors().map((message) => (
                <li key={message}>{message}</li>
              ))}
            </ul>
          )}
        </Alert>
      )}

      <form onSubmit={handleSubmit} noValidate>
        <div className="form-grid">
          <Field
            label="First name"
            name="firstName"
            autoComplete="given-name"
            required
            autoFocus
            value={form.firstName}
            onChange={update('firstName')}
            error={error?.fieldError('firstName')}
          />
          <Field
            label="Last name"
            name="lastName"
            autoComplete="family-name"
            required
            value={form.lastName}
            onChange={update('lastName')}
            error={error?.fieldError('lastName')}
          />
        </div>

        <Field
          label="Work email address"
          type="email"
          name="email"
          autoComplete="username"
          required
          value={form.email}
          onChange={update('email')}
          error={error?.fieldError('email')}
        />

        <Field
          label="Job title"
          name="jobTitle"
          autoComplete="organization-title"
          hint="Optional. Helps facility managers route requests to the right team."
          value={form.jobTitle}
          onChange={update('jobTitle')}
          error={error?.fieldError('jobTitle')}
        />

        <Field
          label="Password"
          type="password"
          name="password"
          autoComplete="new-password"
          required
          value={form.password}
          onChange={update('password')}
          error={error?.fieldError('password')}
        />

        {form.password.length > 0 && <PasswordRequirements password={form.password} email={form.email} />}

        <Field
          label="Confirm password"
          type="password"
          name="confirmPassword"
          autoComplete="new-password"
          required
          value={form.confirmPassword}
          onChange={update('confirmPassword')}
          error={mismatch ? 'The passwords do not match.' : error?.fieldError('confirmPassword')}
        />

        <SubmitButton busy={busy} busyLabel="Creating your account…">
          Create account
        </SubmitButton>

        {!passwordAcceptable && form.password.length > 0 && (
          <p className="muted small">Meet every requirement above to continue.</p>
        )}
      </form>

      <p className="muted small form-footer">
        Already have an account? <Link to="/login">Sign in</Link>
      </p>
    </>
  )
}
