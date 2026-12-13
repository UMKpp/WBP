import type { ReactNode } from 'react'
import type { UseFormRegisterReturn } from 'react-hook-form'
import { z } from 'zod'

export function AdminField({ id, label, registration, error, options, focus = false, type = 'text' }: {
  id: string
  label: string
  registration: UseFormRegisterReturn
  error?: string
  options?: { value: string; label: string }[]
  focus?: boolean
  type?: 'text' | 'number' | 'date'
}) {
  const accessibility = { id, 'aria-invalid': !!error, 'aria-describedby': error ? `${id}-error` : undefined }
  return (
    <div className="mb-3">
      <label className="form-label" htmlFor={id}>{label}</label>
      {options ? (
        <select {...registration} {...accessibility} required autoFocus={focus} className={`form-select ${error ? 'is-invalid' : ''}`}>
          {options.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
        </select>
      ) : (
        <input {...registration} {...accessibility} required autoFocus={focus} type={type} className={`form-control ${error ? 'is-invalid' : ''}`} />
      )}
      {error && <div id={`${id}-error`} className="invalid-feedback">{error}</div>}
    </div>
  )
}

export function AdminTable({ headings, label, children }: { headings: string[]; label: string; children: ReactNode }) {
  return (
    <div className="table-responsive wbp-panel" tabIndex={0} role="region" aria-label={label}>
      <table className="table table-sm align-middle mb-0">
        <thead><tr>{headings.map(heading => <th scope="col" key={heading}>{heading}</th>)}</tr></thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  )
}

export function AdminSearch({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  return <label className="form-label wbp-input-width">{label}
    <input type="search" className="form-control" value={value} maxLength={100} onChange={event => onChange(event.target.value)} />
  </label>
}

export function wholeNumber(minimum: number) {
  return z.string().refine(value => /^-?\d+$/.test(value) && Number(value) >= minimum && Number(value) <= 2_147_483_647,
    `Enter a whole number of at least ${minimum}.`)
}
