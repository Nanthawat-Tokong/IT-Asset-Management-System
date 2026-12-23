import { toast } from 'sonner'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { loanStatusLabel, maintenanceStatusLabel } from '../../lib/labels'
import { linkButton } from '../../components/styles'
import { useCancelLoan, useMyMaintenance, useMyRequests } from './api'

export function MyRequestsPanel() {
  const requests = useMyRequests()
  const repairs = useMyMaintenance()
  const cancel = useCancelLoan()

  return (
    <div className="mt-8 grid gap-6 lg:grid-cols-2">
      <section aria-labelledby="my-requests">
        <h2 id="my-requests" className="mb-2 font-semibold">
          คำขอยืมของฉัน
        </h2>
        {requests.data?.items.length === 0 && <p className="text-sm text-slate-500">ยังไม่มีคำขอ</p>}
        <ul className="space-y-2">
          {requests.data?.items.map((r) => (
            <li key={r.id} className="rounded-xl border border-gray-200 bg-surface p-4 text-sm">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="font-semibold">{r.categoryName}</span>
                <span>{loanStatusLabel[r.status]}</span>
              </div>
              <p>{r.purpose}</p>
              <p className="text-slate-500">{`${formatThaiDate(r.startDate)} – ${formatThaiDate(r.dueDate)}`}</p>
              {r.assetCode && <p className="text-slate-500">เครื่อง: {r.assetCode}</p>}
              {r.status === 'REJECTED' && r.decisionNote && <p className="text-red-700">เหตุผล: {r.decisionNote}</p>}
              {r.status === 'PENDING' && (
                <button
                  type="button"
                  className={linkButton}
                  disabled={cancel.isPending}
                  onClick={() =>
                    cancel.mutate(r.id, {
                      onSuccess: () => toast.success('ยกเลิกคำขอแล้ว'),
                      onError: (error) => toast.error(errorMessage(error)),
                    })
                  }
                >
                  ยกเลิกคำขอ
                </button>
              )}
            </li>
          ))}
        </ul>
      </section>

      <section aria-labelledby="my-repairs">
        <h2 id="my-repairs" className="mb-2 font-semibold">
          งานซ่อมที่ฉันแจ้ง
        </h2>
        {repairs.data?.items.length === 0 && <p className="text-sm text-slate-500">ยังไม่มีรายการแจ้งซ่อม</p>}
        <ul className="space-y-2">
          {repairs.data?.items.map((m) => (
            <li key={m.id} className="rounded-xl border border-gray-200 bg-surface p-4 text-sm">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <span className="font-semibold">{m.assetCode}</span>
                <span>{maintenanceStatusLabel[m.status]}</span>
              </div>
              <p>{m.symptom}</p>
              {m.resolution && <p className="text-slate-600">ผล: {m.resolution}</p>}
            </li>
          ))}
        </ul>
      </section>
    </div>
  )
}
