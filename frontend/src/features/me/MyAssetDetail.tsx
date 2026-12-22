import { NotFoundPage } from '../../components/NotFoundPage'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { StatusBadge } from '../../components/StatusBadge'
import { ApiError } from '../../lib/api'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { useMyAssetByCode } from '../assets/api'
import { AttachmentsPanel } from '../attachments/AttachmentsPanel'
import { todayInBangkok, warrantyTone, warrantyToneClass } from '../assets/warranty'
import { cardClass } from '../../components/styles'

/** What a general user sees after scanning the QR label on an asset they hold. Read only. */
export function MyAssetDetail({ code }: { code: string | undefined }) {
  const asset = useMyAssetByCode(code)

  if (asset.isLoading) return <Spinner />
  if (asset.error instanceof ApiError && asset.error.status === 404) {
    return <NotFoundPage message="ไม่พบทรัพย์สินนี้ในรายการของคุณ" />
  }
  if (!asset.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(asset.error)}
      </p>
    )
  }

  const item = asset.data
  const details: [string, string | null][] = [
    ['ยี่ห้อ/รุ่น', `${item.brand} ${item.model}`],
    ['ประเภท', item.categoryName],
    ['Serial Number', item.serialNumber],
    ['เลขครุภัณฑ์', item.govAssetNo],
    ['สถานที่', item.locationName],
    ['หน่วยงาน', item.departmentName],
    ['เบอร์ Service Desk', item.serviceDeskPhone],
  ]

  return (
    <>
      <PageHeader
        title={
          <span className="flex flex-wrap items-center gap-2">
            {item.assetCode}
            <StatusBadge status={item.status} />
          </span>
        }
      />
      <dl className={`${cardClass} grid gap-x-4 gap-y-3 sm:grid-cols-2`}>
        {details.map(([label, value]) => (
          <div key={label} className="min-w-0">
            <dt className="text-xs text-slate-500">{label}</dt>
            <dd className="break-words text-sm">{value ?? '-'}</dd>
          </div>
        ))}
        <div className="min-w-0">
          <dt className="text-xs text-slate-500">วันสิ้นสุดประกัน</dt>
          <dd className={`text-sm ${warrantyToneClass[warrantyTone(item.warrantyEnd, todayInBangkok())]}`}>
            {formatThaiDate(item.warrantyEnd)}
          </dd>
        </div>
      </dl>
      <div className="mt-4">
        <AttachmentsPanel assetCode={item.assetCode} readOnly />
      </div>
    </>
  )
}
