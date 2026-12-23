import { useState, type ReactNode } from 'react'
import { toast } from 'sonner'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { DataTable, type Column } from '../../components/DataTable'
import { Modal } from '../../components/Modal'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { SearchInput } from '../../components/SearchInput'
import { dangerLinkButton, linkButton, primaryButton } from '../../components/styles'
import type { createCrudHooks, QueryParams } from '../../lib/crud'
import { errorMessage } from '../../lib/forms'

const PAGE_SIZE = 20

export interface CrudFormProps<TItem, TSave> {
  initial?: TItem
  onSubmit(body: TSave): Promise<void>
  onCancel(): void
}

interface CrudTablePageProps<TItem extends { id: string }, TSave> {
  title: string
  hooks: ReturnType<typeof createCrudHooks<TItem, TSave, TSave>>
  columns: Column<TItem>[]
  renderForm(props: CrudFormProps<TItem, TSave>): ReactNode
  extraFilters?: ReactNode
  extraParams?: QueryParams
  showInactiveToggle?: boolean
}

export function CrudTablePage<TItem extends { id: string }, TSave>({
  title,
  hooks,
  columns,
  renderForm,
  extraFilters,
  extraParams,
  showInactiveToggle,
}: CrudTablePageProps<TItem, TSave>) {
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [includeInactive, setIncludeInactive] = useState(false)
  const [editor, setEditor] = useState<{ item?: TItem } | null>(null)
  const [deleting, setDeleting] = useState<TItem | null>(null)

  const list = hooks.useList({
    q,
    page,
    pageSize: PAGE_SIZE,
    includeInactive: includeInactive || undefined,
    ...extraParams,
  })
  const create = hooks.useCreate()
  const update = hooks.useUpdate()
  const remove = hooks.useRemove()

  // Deleting the only row of the last page would otherwise leave an empty page. Adjusted during render (the
  // pattern React recommends over an effect); the guard turns false as soon as the page changes.
  const isPastEnd = page > 1 && list.data?.items.length === 0 && !list.isPlaceholderData
  if (isPastEnd) setPage(page - 1)

  async function save(body: TSave) {
    if (editor?.item) await update.mutateAsync({ id: editor.item.id, body })
    else await create.mutateAsync(body)
    toast.success('บันทึกแล้ว')
    setEditor(null)
  }

  async function confirmDelete() {
    if (!deleting) return
    try {
      await remove.mutateAsync(deleting.id)
      toast.success('ลบแล้ว')
    } catch (error) {
      toast.error(errorMessage(error))
    } finally {
      setDeleting(null)
    }
  }

  const allColumns: Column<TItem>[] = [
    ...columns,
    {
      header: 'จัดการ',
      className: 'w-24 whitespace-nowrap',
      cell: (row) => (
        <span className="flex gap-3">
          <button type="button" className={linkButton} onClick={() => setEditor({ item: row })}>
            แก้ไข
          </button>
          <button type="button" className={dangerLinkButton} onClick={() => setDeleting(row)}>
            ลบ
          </button>
        </span>
      ),
    },
  ]

  return (
    <>
      <PageHeader
        title={title}
        actions={
          <button type="button" className={primaryButton} onClick={() => setEditor({})}>
            เพิ่ม{title}
          </button>
        }
      />

      <div className="mb-3 flex flex-wrap items-center gap-3">
        <SearchInput
          value={q}
          onChange={(value) => {
            setQ(value)
            setPage(1)
          }}
        />
        {extraFilters}
        {showInactiveToggle && (
          <label className="flex items-center gap-2 text-sm text-slate-700">
            <input
              type="checkbox"
              checked={includeInactive}
              onChange={(event) => {
                setIncludeInactive(event.target.checked)
                setPage(1)
              }}
            />
            แสดงรายการที่ปิดใช้งาน
          </label>
        )}
      </div>

      <DataTable
        columns={allColumns}
        rows={list.data?.items}
        rowKey={(row) => row.id}
        isLoading={list.isLoading}
        error={list.error}
      />
      {list.data && <Pagination page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onChange={setPage} />}

      {editor && (
        <Modal title={editor.item ? `แก้ไข${title}` : `เพิ่ม${title}`} onClose={() => setEditor(null)} wide>
          {renderForm({ initial: editor.item, onSubmit: save, onCancel: () => setEditor(null) })}
        </Modal>
      )}

      {deleting && (
        <ConfirmDialog
          title={`ลบ${title}`}
          message="ต้องการลบรายการนี้หรือไม่ การลบไม่สามารถย้อนกลับได้"
          confirmLabel="ยืนยันการลบ"
          busy={remove.isPending}
          onConfirm={() => void confirmDelete()}
          onCancel={() => setDeleting(null)}
        />
      )}
    </>
  )
}

export function ActiveBadge({ isActive }: { isActive: boolean }) {
  return <span className={isActive ? 'text-green-700' : 'text-slate-500'}>{isActive ? 'ใช้งาน' : 'ปิดใช้งาน'}</span>
}
