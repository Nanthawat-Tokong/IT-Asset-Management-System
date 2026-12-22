import { useState, type ComponentPropsWithRef } from 'react'
import { inputClass } from './styles'

type PasswordInputProps = Omit<ComponentPropsWithRef<'input'>, 'type'>

/** A password box with an eye button that shows or hides what was typed. Works inside Field and with register(). */
export function PasswordInput({ className, ...props }: PasswordInputProps) {
  const [visible, setVisible] = useState(false)
  const label = visible ? 'ซ่อนรหัสผ่าน' : 'แสดงรหัสผ่าน'
  return (
    <div className="relative">
      <input {...props} type={visible ? 'text' : 'password'} className={`${className ?? inputClass} pr-10`} />
      <button
        type="button"
        aria-label={label}
        title={label}
        aria-pressed={visible}
        onClick={() => setVisible((v) => !v)}
        className="absolute inset-y-0 right-0 flex w-10 items-center justify-center rounded-r-md text-slate-500 hover:text-slate-800 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-600"
      >
        <svg aria-hidden="true" viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
          <path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z" />
          <circle cx="12" cy="12" r="3" />
          {visible && <path d="M3 3l18 18" />}
        </svg>
      </button>
    </div>
  )
}
