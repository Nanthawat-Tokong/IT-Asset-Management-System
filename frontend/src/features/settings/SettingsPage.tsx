import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { toast } from 'sonner'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { inputClass, primaryButton } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'

type SettingsDto = { alertThresholdsDays: number[]; alertDailyRunTime: string; alertEmailRecipientsRole: 'ADMIN' | 'STAFF' }

/** Whole numbers 1–3650, no repeats; null when the text is not such a list. */
function parseThresholds(text: string): number[] | null {
  const parts = text.split(',').map((p) => p.trim())
  if (parts.length === 0 || parts.length > 10 || parts.some((p) => !/^\d+$/.test(p))) return null
  const days = parts.map(Number)
  if (days.some((d) => d < 1 || d > 3650) || new Set(days).size !== days.length) return null
  return days
}

export function SettingsPage() {
  const queryClient = useQueryClient()
  const settings = useQuery({
    queryKey: ['settings'],
    queryFn: ({ signal }) => apiFetch<SettingsDto>('/settings', { signal }),
  })
  const save = useMutation({
    mutationFn: (body: SettingsDto) => apiFetch<SettingsDto>('/settings', { method: 'PUT', json: body }),
    onSuccess: () => {
      toast.success('บันทึกการตั้งค่าแล้ว')
      return queryClient.invalidateQueries({ queryKey: ['settings'] })
    },
  })
  const [draft, setDraft] = useState<string | null>(null)
  const [invalid, setInvalid] = useState(false)
  const [runTimeDraft, setRunTimeDraft] = useState<string | null>(null)
  const [roleDraft, setRoleDraft] = useState<'ADMIN' | 'STAFF' | null>(null)

  if (settings.isLoading) return <Spinner />
  if (settings.error || !settings.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(settings.error)}
      </p>
    )
  }

  const text = draft ?? settings.data.alertThresholdsDays.join(', ')
  const runTime = runTimeDraft ?? settings.data.alertDailyRunTime
  const role = roleDraft ?? settings.data.alertEmailRecipientsRole
  const submit = (event: React.FormEvent) => {
    event.preventDefault()
    const days = parseThresholds(text)
    setInvalid(days === null)
    if (days && /^([01]\d|2[0-3]):[0-5]\d$/.test(runTime)) {
      save.mutate({ alertThresholdsDays: days, alertDailyRunTime: runTime, alertEmailRecipientsRole: role })
    } else {
      setInvalid(true)
    }
  }

  return (
    <>
      <PageHeader title="ตั้งค่าระบบ" />
      <form onSubmit={submit} className="max-w-md space-y-3">
        <label className="block text-sm font-medium text-slate-700" htmlFor="thresholds">
          แจ้งเตือนล่วงหน้า (วัน คั่นด้วยจุลภาค)
        </label>
        <input
          id="thresholds"
          className={inputClass}
          value={text}
          onChange={(e) => {
            setDraft(e.target.value)
            setInvalid(false)
          }}
        />
        <p className="text-xs text-slate-500">ใช้กับการแจ้งเตือนประกันและไลเซนส์ใกล้หมดอายุ เช่น 90, 30, 7</p>
        <label className="block text-sm font-medium text-slate-700" htmlFor="run-time">
          เวลาสแกนและส่งอีเมลประจำวัน (เวลาไทย)
        </label>
        <input
          id="run-time"
          type="time"
          className={inputClass}
          value={runTime}
          onChange={(e) => {
            setRunTimeDraft(e.target.value)
            setInvalid(false)
          }}
        />
        <label className="block text-sm font-medium text-slate-700" htmlFor="recipients">
          ส่งอีเมลสรุปถึง
        </label>
        <select id="recipients" className={inputClass} value={role} onChange={(e) => setRoleDraft(e.target.value as 'ADMIN' | 'STAFF')}>
          <option value="STAFF">ผู้ดูแลและเจ้าหน้าที่</option>
          <option value="ADMIN">เฉพาะผู้ดูแลระบบ</option>
        </select>
        {(invalid || save.error) && (
          <p role="alert" className="text-sm text-red-700">
            {invalid ? 'ใส่จำนวนวัน 1–3650 ไม่ซ้ำกัน คั่นด้วยจุลภาค (สูงสุด 10 ค่า) และเวลาแบบ HH:mm' : errorMessage(save.error)}
          </p>
        )}
        <button type="submit" className={primaryButton} disabled={save.isPending}>
          บันทึก
        </button>
      </form>
    </>
  )
}
