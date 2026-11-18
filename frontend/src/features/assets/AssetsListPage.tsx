import { Link, useNavigate, useSearchParams } from 'react-router'
import { DataTable, type Column } from '../../components/DataTable'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { StatusBadge } from '../../components/StatusBadge'
import { primaryButton } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import type { AssetListItemDto } from '../../types/api'
import { useAssetList } from './api'
import { AssetFilters, type AssetFilterName } from './AssetFilters'
import { todayInBangkok, warrantyTone, warrantyToneClass } from './warranty'

const PAGE_SIZE = 20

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
      header: 'รหัส',
      className: 'whitespace-nowrap',
      cell: (row) => (
        <Link to={`/assets/${row.id}`} className="font-semibold text-blue-700 hover:underline" onClick={(event) => event.stopPropagation()}>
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
          <Link to="/assets/new" className={primaryButton}>
            เพิ่มทรัพย์สิน
          </Link>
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
      {list.data && <Pagination page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onChange={changePage} />}
    </>
  )
}
