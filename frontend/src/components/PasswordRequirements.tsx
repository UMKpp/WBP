import { maximumPasswordLength, maximumPasswordLengthMessage, passwordRequirements } from '../auth/formSchemas'

const strengthLabels = ['Weak', 'Fair', 'Strong', 'Very Strong']

export function PasswordRequirements({ password, id }: { password: string; id: string }) {
  const requirementsMet = passwordRequirements.map(requirement => requirement.isMet(password))
  const metCount = requirementsMet.filter(Boolean).length
  const isTooLong = password.length > maximumPasswordLength
  const allMet = metCount === passwordRequirements.length && !isTooLong
  const strength = allMet ? 4 : Math.min(3, Math.max(1, metCount - 1))

  return (
    <div className="wbp-password-feedback small mb-3" id={id}>
      <div className="d-flex gap-1 mb-1" aria-hidden="true">
        {strengthLabels.map((label, index) => (
          <span key={label} className={password && index < strength ? 'is-filled' : undefined} />
        ))}
      </div>
      <div role="status">
        <p className="mb-1 fw-semibold">Password strength: {password ? strengthLabels[strength - 1] : 'Enter a password'}</p>
        {allMet && <p className="text-success-emphasis mb-0">&#10003; Your password is strong enough.</p>}
      </div>
      {isTooLong && <p className="text-danger-emphasis mb-0">{maximumPasswordLengthMessage}</p>}
      {!allMet && (
        <ul className="list-unstyled mb-0">
          {passwordRequirements.map(({ message }, index) => (
            <li key={message} className={requirementsMet[index] ? 'text-success-emphasis' : 'text-secondary-emphasis'}>
              <span aria-hidden="true">{requirementsMet[index] ? '✓' : '○'} </span>
              <span className="visually-hidden">{requirementsMet[index] ? 'Met: ' : 'Not met: '}</span>
              {message}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}
