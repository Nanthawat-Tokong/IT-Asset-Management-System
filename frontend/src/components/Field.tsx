import { cloneElement, useId, type ReactElement, type ReactNode } from 'react'

interface FieldProps {
  label: string
  error?: string
  required?: boolean
  hint?: ReactNode
  children: ReactElement<{ id?: string; 'aria-invalid'?: boolean }>
}

/** A label, one input and its error message. The input receives the id that links them. */
export function Field({ label, error, required, hint, children }: FieldProps) {
  const id = useId()
  return (
    <div>
      <label
        htmlFor={id}
        className={`mb-1 block text-sm font-semibold text-slate-700 ${required ? "after:ml-0.5 after:text-red-600 after:content-['*']" : ''}`}
      >
        {label}
      </label>
      {cloneElement(children, { id, 'aria-invalid': Boolean(error) })}
      {hint && <div className="mt-1 text-xs text-slate-500">{hint}</div>}
      {error && (
        <p role="alert" className="mt-1 text-sm text-red-700">
          {error}
        </p>
      )}
    </div>
  )
}
