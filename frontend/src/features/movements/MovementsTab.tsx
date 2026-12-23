import { Spinner } from '../../components/Spinner'
import { formatThaiDateTime } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { movementTypeLabel } from '../../lib/labels'
import type { MovementDto } from '../../types/api'
import { useMovements } from './api'

function change(from: string | null, to: string | null): string | null {
  if (from === to) return null
  return `${from ?? '-'} → ${to ?? '-'}`
}

function details(m: MovementDto): string[] {
  return [
    change(m.fromHolderName, m.toHolderName) && `ผู้ถือ: ${change(m.fromHolderName, m.toHolderName)}`,
    change(m.fromLocationName, m.toLocationName) && `สถานที่: ${change(m.fromLocationName, m.toLocationName)}`,
    change(m.fromDepartmentName, m.toDepartmentName) && `หน่วยงาน: ${change(m.fromDepartmentName, m.toDepartmentName)}`,
  ].filter((line): line is string => Boolean(line))
}

export function MovementsTab({ assetId }: { assetId: string }) {
  const movements = useMovements(assetId)

  if (movements.isLoading) return <Spinner />
  if (movements.error) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(movements.error)}
      </p>
    )
  }
  if (!movements.data || movements.data.items.length === 0) {
    return <p className="text-sm text-slate-600">ยังไม่มีความเคลื่อนไหว</p>
  }

  return (
    <ol className="space-y-3">
      {movements.data.items.map((m) => (
        <li key={m.id} className="rounded-xl border border-gray-200 bg-surface p-4 text-sm">
          <div className="flex flex-wrap justify-between gap-2">
            <span className="font-semibold">{movementTypeLabel[m.type]}</span>
            <span className="text-slate-500">{formatThaiDateTime(m.performedAt)}</span>
          </div>
          {details(m).map((line) => (
            <p key={line}>{line}</p>
          ))}
          <p className="text-slate-500">โดย {m.performedByName}</p>
          {m.note && <p className="mt-1 whitespace-pre-wrap">{m.note}</p>}
        </li>
      ))}
    </ol>
  )
}
