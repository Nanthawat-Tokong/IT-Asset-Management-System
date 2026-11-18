import { secondaryButton } from './styles'

interface PaginationProps {
  page: number
  pageSize: number
  total: number
  onChange: (page: number) => void
}

export function Pagination({ page, pageSize, total, onChange }: PaginationProps) {
  const lastPage = Math.max(1, Math.ceil(total / pageSize))

  return (
    <nav aria-label="เปลี่ยนหน้า" className="mt-3 flex flex-wrap items-center justify-between gap-2 text-sm text-slate-600">
      <span>ทั้งหมด {total.toLocaleString('th-TH')} รายการ</span>
      <span className="flex items-center gap-2">
        <button type="button" className={secondaryButton} disabled={page <= 1} onClick={() => onChange(page - 1)}>
          ก่อนหน้า
        </button>
        <span>
          หน้า {page} / {lastPage}
        </span>
        <button type="button" className={secondaryButton} disabled={page >= lastPage} onClick={() => onChange(page + 1)}>
          ถัดไป
        </button>
      </span>
    </nav>
  )
}
