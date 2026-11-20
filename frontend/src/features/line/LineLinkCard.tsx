import { useState } from 'react'
import { toast } from 'sonner'
import { linkButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import { addFriendUrl, useLineStatus, useNewLinkCode, useUnlinkLine, type LineLinkCode } from './api'

const timeFormat = new Intl.DateTimeFormat('th-TH', { hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Bangkok' })

/** Lets each person receive the daily alert digest on LINE. Shown only when the organisation has turned LINE on. */
export function LineLinkCard() {
  const [code, setCode] = useState<LineLinkCode | null>(null)
  const status = useLineStatus(code !== null)
  const newCode = useNewLinkCode()
  const unlink = useUnlinkLine()

  if (!status.data?.enabled) return null
  const { linked, accountId } = status.data

  async function requestCode() {
    try {
      setCode(await newCode.mutateAsync())
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function stop() {
    try {
      await unlink.mutateAsync()
      setCode(null)
      toast.success('ยกเลิกการแจ้งเตือนทาง LINE แล้ว')
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  return (
    <section className="mb-4 rounded-lg border border-slate-200 bg-white p-4">
      <h2 className="mb-2 font-semibold">รับแจ้งเตือนทาง LINE</h2>
      {linked ? (
        <div className="flex flex-wrap items-center gap-3 text-sm">
          <span className="font-semibold text-green-700">เชื่อมบัญชี LINE แล้ว สรุปแจ้งเตือนประจำวันจะส่งไปที่ LINE ด้วย</span>
          <button type="button" className={linkButton} disabled={unlink.isPending} onClick={() => void stop()}>
            ยกเลิกการเชื่อม
          </button>
        </div>
      ) : (
        <ol className="list-decimal space-y-2 pl-5 text-sm text-slate-700">
          <li>
            เพิ่มเพื่อนบัญชี LINE ขององค์กร{' '}
            {accountId && (
              <a href={addFriendUrl(accountId)} target="_blank" rel="noreferrer" className="font-semibold text-blue-700 hover:underline">
                {accountId}
              </a>
            )}
          </li>
          <li>
            <button type="button" className={secondaryButton} disabled={newCode.isPending} onClick={() => void requestCode()}>
              ขอรหัสเชื่อมบัญชี
            </button>
            {code && (
              <p className="mt-2">
                ส่งรหัส <span className="rounded bg-slate-100 px-2 py-1 font-mono text-lg font-semibold">{code.code}</span> เป็นข้อความถึงบัญชี LINE
                ขององค์กร ภายในเวลา {timeFormat.format(new Date(code.expiresAt))} น.
              </p>
            )}
          </li>
        </ol>
      )}
    </section>
  )
}
