import { Link, useRouteError } from 'react-router'
import { ApiError } from '../lib/api'

/** Shown instead of a page that crashed, so the rest of the app keeps working. */
export function RouteError() {
  const error = useRouteError()
  const traceId = error instanceof ApiError ? error.traceId : undefined

  return (
    <div role="alert" className="p-8 text-center">
      <p className="text-lg font-semibold text-slate-800">เกิดข้อผิดพลาดในการแสดงหน้านี้</p>
      {traceId && <p className="mt-1 text-sm text-slate-500">รหัสอ้างอิง: {traceId}</p>}
      <Link to="/" className="mt-3 inline-block text-sm font-semibold text-brand-700 hover:underline">
        กลับหน้าแรก
      </Link>
    </div>
  )
}
