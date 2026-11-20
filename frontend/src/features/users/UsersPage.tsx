import { useState } from 'react'
import { toast } from 'sonner'
import { DataTable, type Column } from '../../components/DataTable'
import { Modal } from '../../components/Modal'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { SearchInput } from '../../components/SearchInput'
import { inputClass, linkButton, primaryButton } from '../../components/styles'
import { formatThaiDateTime } from '../../lib/dates'
import { roleLabel } from '../../lib/labels'
import type { UserDto } from '../../types/api'
import { ActiveBadge } from '../masterdata/CrudTablePage'
import { userHooks } from './hooks'
import { ResetPasswordDialog } from './ResetPasswordDialog'
import { CreateUserForm, EditUserForm } from './UserForm'

const PAGE_SIZE = 20

function lockedUntilText(lockedUntil: string | null): string {
  return lockedUntil && new Date(lockedUntil).getTime() > Date.now() ? formatThaiDateTime(lockedUntil) : '-'
}

export function UsersPage() {
  const [q, setQ] = useState('')
  const [role, setRole] = useState('')
  const [isActive, setIsActive] = useState('')
  const [page, setPage] = useState(1)
  const [creating, setCreating] = useState(false)
  const [editing, setEditing] = useState<UserDto | null>(null)
  const [resetting, setResetting] = useState<UserDto | null>(null)

  const list = userHooks.useList({ q, role, isActive, page, pageSize: PAGE_SIZE })
  const create = userHooks.useCreate()
  const update = userHooks.useUpdate()

  const columns: Column<UserDto>[] = [
    {
      header: 'ชื่อผู้ใช้',
      cell: (row) => (
        <span className="flex flex-wrap items-center gap-2">
          {row.username}
          {row.isDirectoryAccount && (
            <span className="rounded bg-indigo-50 px-1.5 py-0.5 text-xs font-semibold text-indigo-700">บัญชีองค์กร</span>
          )}
        </span>
      ),
    },
    { header: 'ชื่อ-นามสกุล', cell: (row) => row.fullName },
    { header: 'บทบาท', cell: (row) => roleLabel[row.role] },
    { header: 'หน่วยงาน', cell: (row) => row.departmentName ?? '-' },
    { header: 'สถานะ', cell: (row) => <ActiveBadge isActive={row.isActive} /> },
    { header: 'ถูกล็อกถึง', cell: (row) => lockedUntilText(row.lockedUntil) },
    {
      header: 'จัดการ',
      className: 'whitespace-nowrap',
      cell: (row) => (
        <span className="flex gap-3">
          <button type="button" className={linkButton} onClick={() => setEditing(row)}>
            แก้ไข
          </button>
          {!row.isDirectoryAccount && (
            <button type="button" className={linkButton} onClick={() => setResetting(row)}>
              รีเซ็ตรหัสผ่าน
            </button>
          )}
        </span>
      ),
    },
  ]

  return (
    <>
      <PageHeader
        title="ผู้ใช้งาน"
        actions={
          <button type="button" className={primaryButton} onClick={() => setCreating(true)}>
            เพิ่มผู้ใช้งาน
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
        <select
          aria-label="กรองตามบทบาท"
          className={`${inputClass} sm:w-44`}
          value={role}
          onChange={(event) => {
            setRole(event.target.value)
            setPage(1)
          }}
        >
          <option value="">ทุกบทบาท</option>
          {Object.entries(roleLabel).map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
        <select
          aria-label="กรองตามสถานะ"
          className={`${inputClass} sm:w-44`}
          value={isActive}
          onChange={(event) => {
            setIsActive(event.target.value)
            setPage(1)
          }}
        >
          <option value="">ทุกสถานะ</option>
          <option value="true">ใช้งาน</option>
          <option value="false">ปิดใช้งาน</option>
        </select>
      </div>

      <DataTable columns={columns} rows={list.data?.items} rowKey={(row) => row.id} isLoading={list.isLoading} error={list.error} />
      {list.data && <Pagination page={list.data.page} pageSize={list.data.pageSize} total={list.data.total} onChange={setPage} />}

      {creating && (
        <Modal title="เพิ่มผู้ใช้งาน" onClose={() => setCreating(false)} wide>
          <CreateUserForm
            onCancel={() => setCreating(false)}
            onSubmit={async (body) => {
              await create.mutateAsync(body)
              toast.success('เพิ่มผู้ใช้งานแล้ว')
              setCreating(false)
            }}
          />
        </Modal>
      )}

      {editing && (
        <Modal title="แก้ไขผู้ใช้งาน" onClose={() => setEditing(null)} wide>
          <EditUserForm
            initial={editing}
            onCancel={() => setEditing(null)}
            onSubmit={async (body) => {
              await update.mutateAsync({ id: editing.id, body })
              toast.success('บันทึกแล้ว')
              setEditing(null)
            }}
          />
        </Modal>
      )}

      {resetting && <ResetPasswordDialog user={resetting} onClose={() => setResetting(null)} />}
    </>
  )
}
