import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { DataTable, type Column } from '../../components/DataTable'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { StatusBadge } from '../../components/StatusBadge'
import { primaryButton, secondaryButton } from '../../components/styles'
import { useAuth } from '../../auth/useAuth'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { formatThaiDate } from '../../lib/dates'
import type { AssetListItemDto, BulkKind } from '../../types/api'
import { BulkActionDialog } from '../movements/BulkActionDialog'
import { useAssetList } from './api'
import { AssetFilters, type AssetFilterName } from './AssetFilters'
import { todayInBangkok, warrantyTone, warrantyToneClass } from './warranty'

const PAGE_SIZE = 20
// The report API accepts at most this many assets per label sheet.
const MAX_LABELS = 200

export function AssetsListPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const navigate = useNavigate()

  const filters: Record<AssetFilterName, string> = {
    q: searchParams.get('q') ?? '',
    status: searchParams.get('status') ?? '',
    categoryId: searchParams.get('categoryId') ?? '',
    locationId: searchParams.get('locationId') ?? '',
    departmentId: searchParams.get('departmentId') ?? '',
    warrantyBefore: searchParams.get('warrantyBefore') ?? '',
    sort: searchParams.get('sort') ?? '',
  }
  const page = Math.max(1, Number(searchParams.get('page')) || 1)

  const list = useAssetList({ ...filters, page, pageSize: PAGE_SIZE })
  const today = todayInBangkok()
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [printing, setPrinting] = useState(false)
  const [bulk, setBulk] = useState<BulkKind | null>(null)
  const { user } = useAuth()
  const canMove = user?.role === 'ADMIN' || user?.role === 'STAFF'

  function keepOnlyNotDone(doneIds: string[]) {
    setSelected((current) => new Set([...current].filter((id) => !doneIds.includes(id))))
  }

  function toggle(id: string) {
    setSelected((current) => {
      const next = new Set(current)
      if (next.has(id)) next.delete(id)
      else if (next.size < MAX_LABELS) next.add(id)
      return next
    })
  }

  /** qr-labels: an A4 sheet to cut up. qr-label-roll: one 50 x 30 mm label per page, for a label printer. */
  async function printLabels(report: 'qr-labels' | 'qr-label-roll') {
    setPrinting(true)
    try {
      const query = new URLSearchParams({ format: 'pdf', assetIds: [...selected].join(',') })
      const blob = await apiFetch<Blob>(`/reports/${report}?${query.toString()}`, { blob: true })
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `${report}.pdf`
      link.click()
      URL.revokeObjectURL(url)
      toast.success('ดาวน์โหลดฉลาก QR แล้ว')
    } catch (error) {
      toast.error(errorMessage(error))
    } finally {
      setPrinting(false)
    }
  }

  function changeFilter(name: AssetFilterName, value: string) {
    const next = new URLSearchParams(searchParams)
    if (value) next.set(name, value)
    else next.delete(name)
    next.delete('page')
    // Typing should not fill the history; choosing a filter is a step Back can undo.
    setSearchParams(next, { replace: name === 'q' })
  }

  function changePage(nextPage: number) {
    const next = new URLSearchParams(searchParams)
    next.set('page', String(nextPage))
    setSearchParams(next)
  }

  const columns: Column<AssetListItemDto>[] = [
    {
      header: '',
      cell: (row) => (
        <input
          type="checkbox"
          aria-label={`เลือก ${row.assetCode}`}
          checked={selected.has(row.id)}
          onChange={() => toggle(row.id)}
          onClick={(event) => event.stopPropagation()}
        />
      ),
    },
    {
      header: 'รหัส',
      className: 'whitespace-nowrap',
      cell: (row) => (
        <Link to={`/assets/${row.id}`} className="font-semibold text-brand-700 hover:underline" onClick={(event) => event.stopPropagation()}>
          {row.assetCode}
        </Link>
      ),
    },
    { header: 'เลขครุภัณฑ์', className: 'whitespace-nowrap', cell: (row) => row.govAssetNo ?? '-' },
    { header: 'ประเภท', cell: (row) => row.categoryName },
    { header: 'ยี่ห้อ/รุ่น', cell: (row) => `${row.brand} ${row.model}` },
    { header: 'Serial', cell: (row) => row.serialNumber ?? '-' },
    { header: 'สถานะ', cell: (row) => <StatusBadge status={row.status} /> },
    { header: 'สถานที่', cell: (row) => row.locationName },
    { header: 'ผู้ถือ', cell: (row) => row.holderName ?? '-' },
    {
      header: 'หมดประกัน',
      className: 'whitespace-nowrap',
      cell: (row) => (
        <span className={warrantyToneClass[warrantyTone(row.warrantyEnd, today)]}>{formatThaiDate(row.warrantyEnd)}</span>
      ),
    },
  ]

  return (
    <>
      <PageHeader
        title="ทรัพย์สิน"
        actions={
          <>
            <button type="button" className={secondaryButton} disabled={selected.size === 0 || printing} onClick={() => void printLabels('qr-labels')}>
              {`พิมพ์ฉลาก QR (${selected.size})`}
            </button>
            <button type="button" className={secondaryButton} disabled={selected.size === 0 || printing} onClick={() => void printLabels('qr-label-roll')}>
              {`ฉลากม้วน 50×30 มม. (${selected.size})`}
            </button>
            {canMove && (
              <>
                <button type="button" className={secondaryButton} disabled={selected.size === 0} onClick={() => setBulk('transfer')}>
                  {`โอนย้าย (${selected.size})`}
                </button>
                <button type="button" className={secondaryButton} disabled={selected.size === 0} onClick={() => setBulk('assign')}>
                  {`มอบหมาย (${selected.size})`}
                </button>
                <button type="button" className={secondaryButton} disabled={selected.size === 0} onClick={() => setBulk('unassign')}>
                  {`รับคืน (${selected.size})`}
                </button>
                <button type="button" className={secondaryButton} disabled={selected.size === 0} onClick={() => setSelected(new Set())}>
                  ล้างที่เลือก
                </button>
              </>
            )}
            <Link to="/assets/import" className={secondaryButton}>
              นำเข้าจาก Excel
            </Link>
            <Link to="/assets/new" className={primaryButton}>
              เพิ่มทรัพย์สิน
            </Link>
          </>
        }
      />
      <AssetFilters values={filters} onChange={changeFilter} />
      <DataTable
        columns={columns}
        rows={list.data?.items}
        rowKey={(row) => row.id}
        isLoading={list.isLoading}
        error={list.error}
        onRowClick={(row) => navigate(`/assets/${row.id}`)}
      />
      {bulk && (
        <BulkActionDialog kind={bulk} assetIds={[...selected]} onClose={() => setBulk(null)} onDone={keepOnlyNotDone} />
      )}
      {list.data && <Pagination page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onChange={changePage} />}
    </>
  )
}
