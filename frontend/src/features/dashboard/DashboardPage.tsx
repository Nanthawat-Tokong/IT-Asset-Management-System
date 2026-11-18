import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { assetStatusLabel } from '../../lib/labels'
import type { DashboardSummaryDto } from '../../types/api'

const COLORS = ['#1d4ed8', '#15803d', '#b45309', '#6b7280']

const baht = (value: number) => value.toLocaleString('th-TH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

function Card({ label, value, to }: { label: string; value: string; to?: string }) {
  const body = (
    <>
      <p className="text-sm text-slate-600">{label}</p>
      <p className="text-2xl font-semibold">{value}</p>
    </>
  )
  const cls = 'rounded-lg border border-slate-200 bg-white p-4'
  return to ? (
    <Link to={to} className={`${cls} block hover:border-blue-400`}>
      {body}
    </Link>
  ) : (
    <div className={cls}>{body}</div>
  )
}

export function DashboardPage() {
  const summary = useQuery({
    queryKey: ['dashboard'],
    queryFn: ({ signal }) => apiFetch<DashboardSummaryDto>('/dashboard/summary', { signal }),
  })

  if (summary.isLoading) return <Spinner />
  if (summary.error || !summary.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(summary.error)}
      </p>
    )
  }

  const d = summary.data
  const statusData = d.byStatus.map((s) => ({ name: assetStatusLabel[s.status], count: s.count }))

  return (
    <>
      <PageHeader title="แดชบอร์ด" />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Card label="มูลค่าซื้อรวม (บาท)" value={baht(d.totalPurchaseValue)} />
        <Card label="มูลค่าตามบัญชีรวม (บาท)" value={baht(d.totalBookValue)} />
        <Card label="ใกล้หมดประกัน (30 วัน)" value={String(d.warrantyExpiring30)} to="/reports" />
        <Card label="งานซ่อมค้าง" value={String(d.openRepairs)} to="/maintenance" />
        <Card label="คำขอยืมรออนุมัติ" value={String(d.pendingLoans)} to="/loans" />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-2">
        <section aria-label="จำนวนตามสถานะ" className="rounded-lg border border-slate-200 bg-white p-4">
          <h2 className="mb-2 font-semibold">จำนวนตามสถานะ</h2>
          <div className="h-60">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie data={statusData} dataKey="count" nameKey="name" label>
                  {statusData.map((_, i) => (
                    <Cell key={i} fill={COLORS[i % COLORS.length]} />
                  ))}
                </Pie>
                <Tooltip />
              </PieChart>
            </ResponsiveContainer>
          </div>
          <ul className="mt-2 text-sm">
            {statusData.map((s) => (
              <li key={s.name}>
                {s.name}: {s.count}
              </li>
            ))}
          </ul>
        </section>

        <section aria-label="จำนวนตามประเภท" className="rounded-lg border border-slate-200 bg-white p-4">
          <h2 className="mb-2 font-semibold">จำนวนตามประเภท (ไม่รวมที่จำหน่ายแล้ว)</h2>
          <div className="h-60">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={d.byCategory}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey="name" />
                <YAxis allowDecimals={false} />
                <Tooltip />
                <Bar dataKey="count" name="จำนวน" fill="#1d4ed8" />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </section>

        <section aria-label="จำนวนตามหน่วยงาน" className="rounded-lg border border-slate-200 bg-white p-4 lg:col-span-2">
          <h2 className="mb-2 font-semibold">จำนวนตามหน่วยงาน</h2>
          <table className="w-full text-sm">
            <tbody>
              {d.byDepartment.map((row) => (
                <tr key={row.name} className="border-b border-slate-100">
                  <td className="py-1">{row.name}</td>
                  <td className="text-right">{row.count}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
    </>
  )
}
