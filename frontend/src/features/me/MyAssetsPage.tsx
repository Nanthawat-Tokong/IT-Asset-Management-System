import { useState } from 'react'
import { linkButton, primaryButton } from '../../components/styles'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { Spinner } from '../../components/Spinner'
import { StatusBadge } from '../../components/StatusBadge'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { useMyAssets } from '../assets/api'
import { LoanRequestDialog, RepairDialog } from './MyActionDialogs'
import { MyRequestsPanel } from './MyRequestsPanel'
import { todayInBangkok, warrantyTone, warrantyToneClass } from '../assets/warranty'

const PAGE_SIZE = 20

export function MyAssetsPage() {
  const [page, setPage] = useState(1)
  const assets = useMyAssets({ page, pageSize: PAGE_SIZE })
  const today = todayInBangkok()
  const [loanOpen, setLoanOpen] = useState(false)
  const [repair, setRepair] = useState<{ id: string; code: string } | null>(null)

  return (
    <>
      <PageHeader
        title="ทรัพย์สินของฉัน"
        actions={
          <button type="button" className={primaryButton} onClick={() => setLoanOpen(true)}>
            ขอยืมอุปกรณ์
          </button>
        }
      />

      {assets.isLoading && <Spinner />}
      {assets.error && !assets.data && (
        <p role="alert" className="text-sm text-red-700">
          {errorMessage(assets.error)}
        </p>
      )}
      {assets.data?.items.length === 0 && (
        <p className="rounded-lg border border-slate-200 bg-white p-8 text-center text-sm text-slate-500">
          ยังไม่มีทรัพย์สินที่อยู่ในความครอบครองของคุณ
        </p>
      )}

      <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {assets.data?.items.map((asset) => (
          <li key={asset.id} className="rounded-lg border border-slate-200 bg-white p-4">
            <div className="flex items-start justify-between gap-2">
              <p className="font-semibold">{asset.assetCode}</p>
              <StatusBadge status={asset.status} />
            </div>
            <p className="mt-1 text-sm">{`${asset.brand} ${asset.model}`}</p>
            <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
              <dt className="text-slate-500">Serial</dt>
              <dd className="min-w-0 break-words">{asset.serialNumber ?? '-'}</dd>
              <dt className="text-slate-500">สถานที่</dt>
              <dd className="min-w-0 break-words">{asset.locationName}</dd>
              <dt className="text-slate-500">หมดประกัน</dt>
              <dd className={warrantyToneClass[warrantyTone(asset.warrantyEnd, today)]}>{formatThaiDate(asset.warrantyEnd)}</dd>
            </dl>
            <button type="button" className={`${linkButton} mt-3`} onClick={() => setRepair({ id: asset.id, code: asset.assetCode })}>
              แจ้งซ่อม
            </button>
          </li>
        ))}
      </ul>

      {assets.data && assets.data.total > 0 && (
        <Pagination page={assets.data.page} pageSize={assets.data.pageSize} total={assets.data.total} onChange={setPage} />
      )}

      <MyRequestsPanel />
      {loanOpen && <LoanRequestDialog onClose={() => setLoanOpen(false)} />}
      {repair && <RepairDialog assetId={repair.id} assetCode={repair.code} onClose={() => setRepair(null)} />}
    </>
  )
}
