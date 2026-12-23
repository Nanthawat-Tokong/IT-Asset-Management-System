import { useState } from 'react'
import { toast } from 'sonner'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { loanStatusLabel, maintenanceStatusLabel } from '../../lib/labels'
import { linkButton, primaryButton, secondaryButton } from '../../components/styles'
import { useAnswerHandover, useCancelLoan, useIncomingHandovers, useMyMaintenance, useMyRequests } from './api'
import { HandoverDialog } from './MyActionDialogs'

/** Assets other borrowers are handing on to the caller, each to accept or decline. */
function IncomingHandovers() {
  const offers = useIncomingHandovers()
  const answer = useAnswerHandover()
  if (!offers.data?.length) return null

  const reply = (loanId: string, action: 'accept' | 'decline') =>
    answer.mutate(
      { loanId, action },
      {
        onSuccess: () => toast.success(action === 'accept' ? 'รับทรัพย์สินแล้ว' : 'ไม่รับการส่งต่อแล้ว'),
        onError: (error) => toast.error(errorMessage(error)),
      },
    )

  return (
    <section aria-labelledby="incoming-handovers" className="lg:col-span-2">
      <h2 id="incoming-handovers" className="mb-2 font-semibold">
        มีคนส่งต่อทรัพย์สินให้คุณ
      </h2>
      <ul className="space-y-2">
        {offers.data.map((offer) => (
          <li key={offer.loanId} className="rounded-xl border border-brand-500 bg-brand-50 p-4 text-sm">
            <p className="font-semibold">{`${offer.fromName} ขอส่งต่อ ${offer.assetCode} ให้คุณ`}</p>
            <p className="text-slate-600">{`${offer.categoryName} · คืนภายใน ${formatThaiDate(offer.dueDate)}`}</p>
            {offer.note && <p>{offer.note}</p>}
            <div className="mt-3 flex gap-2">
              <button type="button" className={primaryButton} disabled={answer.isPending} onClick={() => reply(offer.loanId, 'accept')}>
                รับ
              </button>
              <button type="button" className={secondaryButton} disabled={answer.isPending} onClick={() => reply(offer.loanId, 'decline')}>
                ไม่รับ
              </button>
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}

export function MyRequestsPanel() {
  const requests = useMyRequests()
  const repairs = useMyMaintenance()
  const cancel = useCancelLoan()
  const answer = useAnswerHandover()
  const [handingOver, setHandingOver] = useState<{ id: string; assetCode: string } | null>(null)

  return (
    <div className="mt-8 grid gap-6 lg:grid-cols-2">
      <IncomingHandovers />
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
              {r.status === 'APPROVED' && r.assetCode && !r.handoverToName && (
                <button type="button" className={linkButton} onClick={() => setHandingOver({ id: r.id, assetCode: r.assetCode! })}>
                  ส่งต่อให้คนอื่น
                </button>
              )}
              {r.status === 'APPROVED' && r.handoverToName && (
                <div className="mt-1 flex flex-wrap items-center gap-3">
                  <span className="text-amber-700">{`รอ ${r.handoverToName} ตอบรับการส่งต่อ`}</span>
                  <button
                    type="button"
                    className={linkButton}
                    disabled={answer.isPending}
                    onClick={() =>
                      answer.mutate(
                        { loanId: r.id, action: 'cancel' },
                        {
                          onSuccess: () => toast.success('ยกเลิกการส่งต่อแล้ว'),
                          onError: (error) => toast.error(errorMessage(error)),
                        },
                      )
                    }
                  >
                    ยกเลิกการส่งต่อ
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
        {handingOver && (
          <HandoverDialog loanId={handingOver.id} assetCode={handingOver.assetCode} onClose={() => setHandingOver(null)} />
        )}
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
