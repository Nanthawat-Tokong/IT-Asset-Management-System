import { Fragment, useState } from 'react'
import { Spinner } from '../../components/Spinner'
import { linkButton } from '../../components/styles'
import { formatThaiDateTime } from '../../lib/dates'
import { auditActionLabel, entityTypeLabel } from '../../lib/labels'
import type { AuditLogDto } from '../../types/api'
import { AuditDiff } from './AuditDiff'

interface AuditLogTableProps {
  logs: AuditLogDto[] | undefined
  isLoading?: boolean
  error?: unknown
}

export function AuditLogTable({ logs, isLoading, error }: AuditLogTableProps) {
  const [openId, setOpenId] = useState<number | null>(null)

  if (error && !logs) {
    return (
      <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
        {error instanceof Error ? error.message : 'โหลดข้อมูลไม่สำเร็จ'}
      </p>
    )
  }
  if (isLoading && !logs) return <Spinner />

  return (
    <div className="max-w-full overflow-x-auto rounded-2xl border border-gray-200 bg-surface shadow-theme-xs">
      <table className="w-full text-left text-sm">
        <thead className="border-b border-slate-200 bg-slate-50 text-xs text-slate-600">
          <tr>
            {['เวลา', 'ผู้ใช้', 'การกระทำ', 'ข้อมูล', 'รหัสข้อมูล', 'IP', ''].map((header) => (
              <th key={header} scope="col" className="whitespace-nowrap px-3 py-2 font-semibold">
                {header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {logs?.map((log) => (
            <Fragment key={log.id}>
              <tr>
                <td className="whitespace-nowrap px-3 py-2">{formatThaiDateTime(log.at)}</td>
                <td className="px-3 py-2">{log.userFullName ?? '-'}</td>
                <td className="whitespace-nowrap px-3 py-2">{auditActionLabel[log.action]}</td>
                <td className="px-3 py-2">{entityTypeLabel[log.entityType] ?? log.entityType}</td>
                <td className="max-w-40 truncate px-3 py-2 font-mono text-xs" title={log.entityId ?? undefined}>
                  {log.entityId ?? '-'}
                </td>
                <td className="px-3 py-2 font-mono text-xs">{log.ip ?? '-'}</td>
                <td className="px-3 py-2">
                  <button
                    type="button"
                    className={linkButton}
                    aria-expanded={openId === log.id}
                    onClick={() => setOpenId(openId === log.id ? null : log.id)}
                  >
                    {openId === log.id ? 'ซ่อน' : 'ดู'}
                  </button>
                </td>
              </tr>
              {openId === log.id && (
                <tr>
                  <td colSpan={7} className="bg-slate-50 px-3 py-2">
                    <AuditDiff before={log.before} after={log.after} />
                  </td>
                </tr>
              )}
            </Fragment>
          ))}
          {logs?.length === 0 && (
            <tr>
              <td colSpan={7} className="px-3 py-8 text-center text-slate-500">
                ไม่พบข้อมูล
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  )
}
