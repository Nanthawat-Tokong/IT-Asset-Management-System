import { useState } from 'react'
import { Field } from '../../components/Field'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { inputClass } from '../../components/styles'
import { startOfBangkokDay, startOfNextBangkokDay } from '../../lib/dates'
import { auditActionLabel, entityTypeLabel } from '../../lib/labels'
import { useAuditLogs } from './api'
import { AuditLogTable } from './AuditLogTable'

const PAGE_SIZE = 20

export function AuditLogPage() {
  const [action, setAction] = useState('')
  const [entityType, setEntityType] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(1)

  const logs = useAuditLogs({
    action,
    entityType,
    from: from ? startOfBangkokDay(from) : undefined,
    to: to ? startOfNextBangkokDay(to) : undefined,
    page,
    pageSize: PAGE_SIZE,
  })

  function changeFilter(apply: (value: string) => void) {
    return (event: { target: { value: string } }) => {
      apply(event.target.value)
      setPage(1)
    }
  }

  return (
    <>
      <PageHeader title="ประวัติการใช้งานระบบ" />

      <div className="mb-3 grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="การกระทำ">
          <select className={inputClass} value={action} onChange={changeFilter(setAction)}>
            <option value="">ทั้งหมด</option>
            {Object.entries(auditActionLabel).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
        <Field label="ข้อมูล">
          <select className={inputClass} value={entityType} onChange={changeFilter(setEntityType)}>
            <option value="">ทั้งหมด</option>
            {Object.entries(entityTypeLabel).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
        <Field label="ตั้งแต่วันที่">
          <input className={inputClass} type="date" value={from} onChange={changeFilter(setFrom)} />
        </Field>
        <Field label="ถึงวันที่">
          <input className={inputClass} type="date" value={to} onChange={changeFilter(setTo)} />
        </Field>
      </div>

      <AuditLogTable logs={logs.data?.items} isLoading={logs.isLoading} error={logs.error} />
      {logs.data && <Pagination page={logs.data.page} pageSize={logs.data.pageSize} total={logs.data.total} onChange={setPage} />}
    </>
  )
}
