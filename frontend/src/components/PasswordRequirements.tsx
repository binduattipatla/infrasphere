/**
 * Live feedback against the same rules `PasswordPolicy.cs` enforces.
 *
 * This is a convenience, not a check: the server validates independently and its answer is
 * the one that counts. Keeping the two lists in step matters, though — a user told their
 * password is fine and then refused on submit will reasonably conclude the thing is broken.
 */

export interface PasswordRule {
  label: string
  satisfied: boolean
}

const COMMON_WORDS = [
  'password',
  'passw0rd',
  'welcome1',
  'letmein',
  'qwerty123',
  'administrator',
  'changeme',
  'infrasphere',
  'iloveyou',
]

export function evaluatePassword(password: string, email?: string): PasswordRule[] {
  const localPart = email?.split('@')[0] ?? ''

  return [
    { label: 'At least 12 characters', satisfied: password.length >= 12 },
    { label: 'An uppercase letter', satisfied: /[A-Z]/.test(password) },
    { label: 'A lowercase letter', satisfied: /[a-z]/.test(password) },
    { label: 'A number', satisfied: /[0-9]/.test(password) },
    { label: 'A symbol', satisfied: /[^A-Za-z0-9]/.test(password) },
    {
      label: 'Not a common or guessable password',
      satisfied: password.length > 0 && !COMMON_WORDS.some((word) => password.toLowerCase().includes(word)),
    },
    {
      label: 'Does not contain your email address',
      satisfied: localPart.length < 4 || !password.toLowerCase().includes(localPart.toLowerCase()),
    },
  ]
}

export function passwordMeetsPolicy(password: string, email?: string): boolean {
  return evaluatePassword(password, email).every((rule) => rule.satisfied)
}

export function PasswordRequirements({ password, email }: { password: string; email?: string }) {
  const rules = evaluatePassword(password, email)

  return (
    <ul className="requirements" aria-label="Password requirements">
      {rules.map((rule) => (
        <li
          key={rule.label}
          className={rule.satisfied ? 'requirements__item requirements__item--met' : 'requirements__item'}
        >
          <span aria-hidden="true">{rule.satisfied ? '✓' : '○'}</span>
          <span>{rule.label}</span>
          <span className="visually-hidden">{rule.satisfied ? ' — met' : ' — not yet met'}</span>
        </li>
      ))}
    </ul>
  )
}
