import { Link } from 'react-router'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { secondaryButton } from '../../components/styles'
import { formatThaiDateTime } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { LineLinkCard } from '../line/LineLinkCard'
import { useMarkRead, useNotifications } from './api'

export function NotificationsPage() {
  const list = useNotifications()
  const markRead = useMarkRead()

  if (list.isLoading) return <Spinner />
  if (list.error || !list.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(list.error)}
      </p>
    )
  }

  return (
    <>
      <PageHeader
        title="การแจ้งเตือน"
        actions={
          <button type="button" className={secondaryButton} onClick={() => markRead.mutate('all')}>
            อ่านทั้งหมดแล้ว
          </button>
        }
      />
      <LineLinkCard />
      {list.data.items.length === 0 ? (
        <p className="text-sm text-slate-600">ไม่มีการแจ้งเตือน</p>
      ) : (
        <ul className="space-y-2">
          {list.data.items.map((n) => (
            <li
              key={n.id}
              className={`flex flex-wrap items-center justify-between gap-2 rounded-lg border p-3 text-sm ${n.isRead ? 'border-slate-200 bg-white text-slate-600' : 'border-blue-200 bg-blue-50'}`}
            >
              <div>
                {n.link ? (
                  <Link to={n.link} className="font-semibold text-blue-800 underline" onClick={() => !n.isRead && markRead.mutate(n.id)}>
                    {n.message}
                  </Link>
                ) : (
                  <span className="font-semibold">{n.message}</span>
                )}
                <p className="text-xs text-slate-500">{formatThaiDateTime(n.createdAt)}</p>
              </div>
              {!n.isRead && (
                <button type="button" className={secondaryButton} onClick={() => markRead.mutate(n.id)}>
                  ทำเครื่องหมายว่าอ่านแล้ว
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
    </>
  )
}
