import { forwardRef, useId } from 'react'
import type { InputHTMLAttributes, ReactNode } from 'react'

interface FieldProps extends InputHTMLAttributes<HTMLInputElement> {
  label: string
  /** Message from the API or from local validation. Presence of it marks the field invalid. */
  error?: string | undefined
  hint?: ReactNode
}

/**
 * A labelled input wired for screen readers: the label is associated with the control, the
 * hint and error are referenced by `aria-describedby`, and `aria-invalid` is set so the
 * failure is announced rather than only coloured red.
 */
export const Field = forwardRef<HTMLInputElement, FieldProps>(function Field(
  { label, error, hint, id, ...inputProps },
  ref,
) {
  const generatedId = useId()
  const fieldId = id ?? generatedId
  const errorId = `${fieldId}-error`
  const hintId = `${fieldId}-hint`

  const describedBy = [hint ? hintId : null, error ? errorId : null].filter(Boolean).join(' ')

  return (
    <div className="field">
      <label className="field__label" htmlFor={fieldId}>
        {label}
      </label>

      <input
        {...inputProps}
        id={fieldId}
        ref={ref}
        className={error ? 'field__input field__input--invalid' : 'field__input'}
        aria-invalid={error ? true : undefined}
        aria-describedby={describedBy || undefined}
      />

      {hint && (
        <p className="field__hint" id={hintId}>
          {hint}
        </p>
      )}

      {error && (
        <p className="field__error" id={errorId}>
          {error}
        </p>
      )}
    </div>
  )
})

interface AlertProps {
  tone: 'error' | 'success' | 'info'
  title?: string
  children: ReactNode
}

export function Alert({ tone, title, children }: AlertProps) {
  return (
    <div
      className={`alert alert--${tone}`}
      // Errors interrupt; confirmations wait their turn.
      role={tone === 'error' ? 'alert' : 'status'}
      aria-live={tone === 'error' ? 'assertive' : 'polite'}
    >
      {title && <strong className="alert__title">{title}</strong>}
      <div>{children}</div>
    </div>
  )
}

interface SubmitButtonProps {
  busy: boolean
  busyLabel: string
  children: ReactNode
}

export function SubmitButton({ busy, busyLabel, children }: SubmitButtonProps) {
  return (
    <button type="submit" className="button button--primary" disabled={busy}>
      {busy && <span className="spinner spinner--inline" aria-hidden="true" />}
      {busy ? busyLabel : children}
    </button>
  )
}
