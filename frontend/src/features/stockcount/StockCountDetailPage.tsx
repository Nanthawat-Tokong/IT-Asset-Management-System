import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { toast } from 'sonner'
import { AssetCodeLink } from '../../components/AssetCodeLink'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { DataTable, type Column } from '../../components/DataTable'
import { Field } from '../../components/Field'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { Spinner } from '../../components/Spinner'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { stockCountResultLabel, stockCountStatusLabel } from '../../lib/labels'
import type { StockCountItemDto, StockCountResult } from '../../types/api'
import { useCloseStockCount, useStockCount, useStockCountItems } from './api'

const PAGE_SIZE = 50

async function download(id: string, format: 'pdf' | 'xlsx') {
  const blob = await apiFetch<Blob>(`/reports/stock-count-result?format=${format}&stockCountId=${id}`, { blob: true })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = `stock-count-result.${format}`
  link.click()
  URL.revokeObjectURL(url)
}

export function StockCountDetailPage() {
  const { id = '' } = useParams()
  const count = useStockCount(id)
  const close = useCloseStockCount(id)
  const [result, setResult] = useState<StockCountResult | ''>('')
  const [page, setPage] = useState(1)
  const [confirming, setConfirming] = useState(false)
  const items = useStockCountItems(id, { result: result || undefined, page, pageSize: PAGE_SIZE })

  if (count.isLoading) return <Spinner />
  if (count.error || !count.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(count.error)}
      </p>
    )
  }
  const c = count.data

  const report = async (format: 'pdf' | 'xlsx') => {
    try {
      await download(id, format)
      toast.success('ดาวน์โหลดรายงานแล้ว')
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  const columns: Column<StockCountItemDto>[] = [
    { header: 'รหัส', cell: (i) => <AssetCodeLink code={i.assetCode} to={`/assets/${i.assetId}`} /> },
    { header: 'ยี่ห้อ/รุ่น', cell: (i) => `${i.brand ?? ''} ${i.model ?? ''}`.trim() || '-' },
    { header: 'Serial', cell: (i) => i.serialNumber ?? '-' },
    { header: 'สถานที่ที่ควรอยู่', cell: (i) => i.expectedLocationName },
    { header: 'ผล', cell: (i) => stockCountResultLabel[i.result] },
    { header: 'พบที่', cell: (i) => i.foundLocationName ?? '-' },
  ]

  return (
    <>
      <PageHeader
        title={`${c.name} (${stockCountStatusLabel[c.status]})`}
        actions={
          <>
            {c.status === 'OPEN' && (
              <>
                <Link className={primaryButton} to={`/stock-counts/${id}/scan`}>
                  สแกน
                </Link>
                <button type="button" className={secondaryButton} onClick={() => setConfirming(true)}>
                  ปิดรอบ
                </button>
              </>
            )}
            <button type="button" className={secondaryButton} onClick={() => void report('pdf')}>
              รายงาน PDF
            </button>
            <button type="button" className={secondaryButton} onClick={() => void report('xlsx')}>
              รายงาน Excel
            </button>
          </>
        }
      />
      <dl className="mb-4 grid grid-cols-2 gap-3 sm:grid-cols-5">
        {(
          [
            ['ทั้งหมด', c.total],
            ['พบ', c.found],
            ['ผิดที่', c.misplaced],
            ['ไม่พบ', c.missing],
            ['ยังไม่ตรวจ', c.pending],
          ] as const
        ).map(([label, value]) => (
          <div key={label} className="rounded-md border border-slate-200 bg-surface p-3">
            <dt className="text-sm text-slate-600">{label}</dt>
            <dd className="text-2xl font-semibold text-slate-900">{value}</dd>
          </div>
        ))}
      </dl>
      <div className="mb-3 max-w-xs">
        <Field label="กรองตามผล">
          <select
            className={inputClass}
            value={result}
            onChange={(e) => {
              setResult(e.target.value as StockCountResult | '')
              setPage(1)
            }}
          >
            <option value="">ทั้งหมด</option>
            {(Object.keys(stockCountResultLabel) as StockCountResult[]).map((r) => (
              <option key={r} value={r}>
                {stockCountResultLabel[r]}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <DataTable columns={columns} rows={items.data?.items} rowKey={(i) => i.assetId} isLoading={items.isLoading} error={items.error} emptyText="ไม่มีรายการ" />
      {items.data && items.data.total > 0 && (
        <Pagination page={items.data.page} pageSize={items.data.pageSize} total={items.data.total} onChange={setPage} />
      )}
      {confirming && (
        <ConfirmDialog
          title="ปิดรอบตรวจนับ"
          message={`ทรัพย์สินที่ยังไม่ตรวจ ${c.pending} รายการจะถูกบันทึกเป็น "ไม่พบ" และแก้ไขผลภายหลังไม่ได้`}
          confirmLabel="ปิดรอบ"
          busy={close.isPending}
          onCancel={() => setConfirming(false)}
          onConfirm={() =>
            close.mutate(undefined, {
              onSuccess: () => {
                toast.success('ปิดรอบตรวจนับแล้ว')
                setConfirming(false)
              },
              onError: (error) => toast.error(errorMessage(error)),
            })
          }
        />
      )}
    </>
  )
}
