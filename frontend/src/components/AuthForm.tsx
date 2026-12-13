import type { ReactNode } from 'react'
import type { FieldValues, Path, UseFormRegisterReturn, UseFormSetError } from 'react-hook-form'
import type { ZodType } from 'zod'

export function AuthForm({ title, description, children }: { title: string; description: string; children: ReactNode }) {
  return (
    <main className="container py-4 py-md-5">
      <section className="wbp-panel wbp-auth-panel mx-auto p-3 p-sm-4 p-md-5">
        <h1 className="h2 mb-2">{title}</h1>
        <p className="text-body-secondary mb-4">{description}</p>
        {children}
      </section>
    </main>
  )
}

export function FormField({
  id, label, registration, error, type = 'text', autoComplete,
}: {
  id: string
  label: string
  registration: UseFormRegisterReturn
  error?: string
  type?: 'text' | 'email' | 'password'
  autoComplete: string
}) {
  return (
    <div className="mb-3">
      <label className="form-label" htmlFor={id}>{label}</label>
      <input
        {...registration}
        id={id}
        className={`form-control ${error ? 'is-invalid' : ''}`}
        type={type}
        autoComplete={autoComplete}
        aria-invalid={!!error}
        aria-describedby={error ? `${id}-error` : undefined}
        required
      />
      {error && <div className="invalid-feedback" id={`${id}-error`}>{error}</div>}
    </div>
  )
}

export function validateForm<T extends FieldValues>(schema: ZodType<T>, values: T, setError: UseFormSetError<T>) {
  const result = schema.safeParse(values)
  if (result.success) return result.data
  const invalidFields = new Set<Path<T>>()
  for (const issue of result.error.issues) {
    const field = issue.path[0] as Path<T>
    if (invalidFields.has(field)) continue
    setError(field, { type: 'validation', message: issue.message }, { shouldFocus: invalidFields.size === 0 })
    invalidFields.add(field)
  }
  return undefined
}
