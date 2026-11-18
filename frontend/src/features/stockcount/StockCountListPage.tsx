import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { DataTable, type Column } from '../../components/DataTable'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { inputClass, linkButton, primaryButton, secondaryButton } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { stockCountStatusLabel } from '../../lib/labels'
import type { StockCountDto } from '../../types/api'
import { useOpenStockCount, useStockCounts } from './api'

const PAGE_SIZE = 20

function OpenDialog({ onClose }: { onClose(): void }) {
  const open = useOpenStockCount()
  const navigate = useNavigate()
  const [name, setName] = useState('')

  const submit = (event: React.FormEvent) => {
    event.preventDefault()
    open.mutate(name.trim(), {
      onSuccess: (created) => {
        toast.success('เปิดรอบตรวจนับแล้ว')
        navigate(`/stock-counts/${created.id}`)
      },
      onError: (error) => toast.error(errorMessage(error)),
    })
  }

  return (
    <Modal title="เปิดรอบตรวจนับ" onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        <Field label="ชื่อรอบ" required>
          <input className={inputClass} maxLength={200} value={name} onChange={(e) => setName(e.target.value)} />
        </Field>
        <p className="text-sm text-slate-600">ระบบจะบันทึกรายการทรัพย์สินที่ยังไม่จำหน่ายทั้งหมดเป็น "ยังไม่ตรวจ" เปิดได้ครั้งละ 1 รอบ</p>
        <div className="flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button type="submit" className={primaryButton} disabled={open.isPending || !name.trim()}>
            เปิดรอบ
          </button>
        </div>
      </form>
    </Modal>
  )
}

export function StockCountListPage() {
  const [page, setPage] = useState(1)
  const [opening, setOpening] = useState(false)
  const counts = useStockCounts({ page, pageSize: PAGE_SIZE })

  const columns: Column<StockCountDto>[] = [
    {
      header: 'ชื่อรอบ',
      cell: (c) => (
        <Link className={linkButton} to={`/stock-counts/${c.id}`}>
          {c.name}
        </Link>
      ),
    },
    { header: 'ปีงบประมาณ', cell: (c) => c.fiscalYear },
    { header: 'สถานะ', cell: (c) => stockCountStatusLabel[c.status] },
    { header: 'เปิดเมื่อ', cell: (c) => formatThaiDate(c.openedAt) },
    { header: 'ตรวจแล้ว', cell: (c) => `${c.total - c.pending} / ${c.total}` },
  ]

  return (
    <>
      <PageHeader
        title="ตรวจนับทรัพย์สิน"
        actions={
          <button type="button" className={primaryButton} onClick={() => setOpening(true)}>
            เปิดรอบตรวจนับ
          </button>
        }
      />
      <DataTable columns={columns} rows={counts.data?.items} rowKey={(c) => c.id} isLoading={counts.isLoading} error={counts.error} emptyText="ยังไม่มีรอบตรวจนับ" />
      {counts.data && counts.data.total > 0 && (
        <Pagination page={counts.data.page} pageSize={counts.data.pageSize} total={counts.data.total} onChange={setPage} />
      )}
      {opening && <OpenDialog onClose={() => setOpening(false)} />}
    </>
  )
}
