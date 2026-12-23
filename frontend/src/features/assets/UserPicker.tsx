import { useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { inputClass, linkButton } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { toQueryString } from '../../lib/crud'
import type { UserLookupDto } from '../../types/api'

const DEBOUNCE_MS = 300

interface UserPickerProps {
  id?: string
  value: string | ''
  onChange(id: string | ''): void
}

export function UserPicker({ id, value, onChange }: UserPickerProps) {
  const [text, setText] = useState('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState<UserLookupDto | null>(null)

  useEffect(() => {
    const timer = setTimeout(() => setSearch(text.trim()), DEBOUNCE_MS)
    return () => clearTimeout(timer)
  }, [text])

  const results = useQuery({
    queryKey: ['users', 'lookup', search],
    queryFn: ({ signal }) => apiFetch<UserLookupDto[]>(`/users/lookup${toQueryString({ q: search })}`, { signal }),
    enabled: search !== '' && !value,
  })

  if (value && selected) {
    return (
      <div className="flex items-center justify-between gap-2 rounded-md border border-slate-300 px-3 py-2 text-sm">
        <span>
          {selected.fullName} ({selected.username})
        </span>
        <button
          type="button"
          className={linkButton}
          onClick={() => {
            setSelected(null)
            setText('')
            setSearch('')
            onChange('')
          }}
        >
          เปลี่ยน
        </button>
      </div>
    )
  }

  return (
    <div>
      <input
        id={id}
        type="search"
        className={inputClass}
        placeholder="พิมพ์ชื่อหรือชื่อผู้ใช้"
        autoComplete="off"
        value={text}
        onChange={(event) => setText(event.target.value)}
      />
      {search !== '' && results.data && (
        <ul className="mt-1 max-h-48 overflow-y-auto rounded-md border border-slate-200 bg-surface text-sm">
          {results.data.map((user) => (
            <li key={user.id}>
              <button
                type="button"
                className="block w-full px-3 py-2 text-left hover:bg-brand-50"
                onClick={() => {
                  setSelected(user)
                  onChange(user.id)
                }}
              >
                {user.fullName} ({user.username}){user.departmentName ? ` - ${user.departmentName}` : ''}
              </button>
            </li>
          ))}
          {results.data.length === 0 && <li className="px-3 py-2 text-slate-500">ไม่พบผู้ใช้</li>}
        </ul>
      )}
    </div>
  )
}
