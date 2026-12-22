import { Link } from 'react-router'

export function ForbiddenPage() {
  return (
    <div className="p-8 text-center">
      <p className="text-lg font-semibold text-slate-800">คุณไม่มีสิทธิ์เข้าถึงหน้านี้</p>
      <Link to="/" className="mt-3 inline-block text-sm font-semibold text-brand-700 hover:underline">
        กลับหน้าแรก
      </Link>
    </div>
  )
}
