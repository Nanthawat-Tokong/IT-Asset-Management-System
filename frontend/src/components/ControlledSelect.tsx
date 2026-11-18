import type { SelectHTMLAttributes } from 'react'
import { Controller, type Control, type FieldValues, type Path } from 'react-hook-form'
import { inputClass } from './styles'

interface ControlledSelectProps<T extends FieldValues>
  extends Omit<SelectHTMLAttributes<HTMLSelectElement>, 'name' | 'value' | 'defaultValue' | 'onChange'> {
  control: Control<T>
  name: Path<T>
  onValueChange?: (value: string) => void
}

/**
 * A select whose options arrive from the API. Being controlled, it shows the form's value
 * even when that value's option loads after the first render.
 */
export function ControlledSelect<T extends FieldValues>({
  control,
  name,
  onValueChange,
  children,
  ...selectProps
}: ControlledSelectProps<T>) {
  return (
    <Controller
      control={control}
      name={name}
      render={({ field }) => (
        <select
          className={inputClass}
          {...selectProps}
          name={field.name}
          ref={field.ref}
          value={field.value ?? ''}
          onBlur={field.onBlur}
          onChange={(event) => {
            field.onChange(event)
            onValueChange?.(event.target.value)
          }}
        >
          {children}
        </select>
      )}
    />
  )
}
