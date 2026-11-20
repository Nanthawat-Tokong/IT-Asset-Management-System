import { useEffect, useRef, useState } from 'react'
import { inputClass } from './styles'

const DEBOUNCE_MS = 300

interface SearchInputProps {
  value: string
  onChange: (value: string) => void
  placeholder?: string
  maxLength?: number
}

/** Reports the text only after typing pauses, so each key press does not call the API. */
export function SearchInput({ value, onChange, placeholder = 'ค้นหา', maxLength }: SearchInputProps) {
  const [text, setText] = useState(value)
  const [lastValue, setLastValue] = useState(value)
  const onChangeRef = useRef(onChange)

  useEffect(() => {
    onChangeRef.current = onChange
  }, [onChange])

  // Follows outside changes, such as the browser's Back button. Adjusted during render rather than in an
  // effect, so the input never shows the stale text for one extra render.
  if (value !== lastValue) {
    setLastValue(value)
    setText(value)
  }

  useEffect(() => {
    if (text === value) return
    const timer = setTimeout(() => onChangeRef.current(text), DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [text, value])

  return (
    <input
      type="search"
      aria-label={placeholder}
      placeholder={placeholder}
      className={`${inputClass} sm:w-72`}
      value={text}
      maxLength={maxLength}
      onChange={(event) => setText(event.target.value)}
    />
  )
}
