import { Link } from 'react-router'

export function NotFoundPage({ message = 'ไม่พบหน้าที่ต้องการ' }: { message?: string }) {
  return (
    <div className="p-8 text-center">
      <p className="text-lg font-semibold text-slate-800">{message}</p>
      <Link to="/" className="mt-3 inline-block text-sm font-semibold text-brand-700 hover:underline">
        กลับหน้าแรก
      </Link>
    </div>
  )
}
