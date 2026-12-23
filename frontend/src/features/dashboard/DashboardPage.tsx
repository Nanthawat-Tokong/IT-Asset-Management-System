import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import { Icon, type IconName } from '../../components/icons'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { cardClass } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { assetStatusLabel } from '../../lib/labels'
import type { DashboardSummaryDto } from '../../types/api'

const COLORS = ['#465fff', '#12b76a', '#f79009', '#98a2b3']
// CSS colours, so the charts follow light and dark mode with the rest of the page (index.css).
const tick = { fill: 'var(--color-gray-500)' }
const tooltipStyle = {
  backgroundColor: 'var(--color-surface)',
  borderColor: 'var(--color-gray-200)',
  borderRadius: 8,
  color: 'var(--color-gray-800)',
}

const baht = (value: number) => value.toLocaleString('th-TH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

type Tone = 'brand' | 'green' | 'amber' | 'red' | 'gray'

const toneClass: Record<Tone, string> = {
  brand: 'bg-brand-50 text-brand-500',
  green: 'bg-green-50 text-green-600',
  amber: 'bg-amber-50 text-amber-600',
  red: 'bg-red-50 text-red-600',
  gray: 'bg-gray-100 text-gray-600',
}

function Card({ label, value, to, icon, tone }: { label: string; value: string; to?: string; icon: IconName; tone: Tone }) {
  const body = (
    <>
      <span className={`flex h-12 w-12 shrink-0 items-center justify-center rounded-xl ${toneClass[tone]}`}>
        <Icon name={icon} className="h-6 w-6" />
      </span>
      <span className="mt-5 block min-w-0">
        <span className="block text-sm text-gray-500">{label}</span>
        <span className="mt-1 block text-title-sm font-bold break-words text-gray-800">{value}</span>
      </span>
    </>
  )
  return to ? (
    <Link to={to} data-metric-card className={`${cardClass} block transition-colors hover:border-brand-300`}>
      {body}
    </Link>
  ) : (
    <div data-metric-card className={cardClass}>
      {body}
    </div>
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
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <Card label="มูลค่าซื้อรวม (บาท)" value={baht(d.totalPurchaseValue)} icon="money" tone="brand" />
        <Card label="มูลค่าตามบัญชีรวม (บาท)" value={baht(d.totalBookValue)} icon="money" tone="green" />
        <Card label="ใกล้หมดประกัน (30 วัน)" value={String(d.warrantyExpiring30)} to="/reports" icon="shield" tone="amber" />
        <Card label="งานซ่อมค้าง" value={String(d.openRepairs)} to="/maintenance" icon="wrench" tone="red" />
        <Card label="คำขอยืมรออนุมัติ" value={String(d.pendingLoans)} to="/loans" icon="loan" tone="gray" />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-2">
        <section aria-label="จำนวนตามสถานะ" className={cardClass}>
          <h2 className="mb-4 text-lg font-semibold text-gray-800">จำนวนตามสถานะ</h2>
          <div className="h-60">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie data={statusData} dataKey="count" nameKey="name" label>
                  {statusData.map((_, i) => (
                    <Cell key={i} fill={COLORS[i % COLORS.length]} />
                  ))}
                </Pie>
                <Tooltip contentStyle={tooltipStyle} itemStyle={{ color: 'var(--color-gray-800)' }} />
              </PieChart>
            </ResponsiveContainer>
          </div>
          <ul className="mt-2 text-sm text-gray-600">
            {statusData.map((s) => (
              <li key={s.name}>
                {s.name}: {s.count}
              </li>
            ))}
          </ul>
        </section>

        <section aria-label="จำนวนตามประเภท" className={cardClass}>
          <h2 className="mb-4 text-lg font-semibold text-gray-800">จำนวนตามประเภท (ไม่รวมที่จำหน่ายแล้ว)</h2>
          <div className="h-60">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={d.byCategory}>
                <CartesianGrid strokeDasharray="3 3" stroke="var(--color-gray-200)" vertical={false} />
                <XAxis dataKey="name" tick={tick} />
                <YAxis allowDecimals={false} tick={tick} />
                <Tooltip contentStyle={tooltipStyle} cursor={{ fill: 'var(--color-gray-100)' }} />
                <Bar dataKey="count" name="จำนวน" fill="#465fff" radius={[6, 6, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </section>

        <section aria-label="จำนวนตามหน่วยงาน" className={`${cardClass} lg:col-span-2`}>
          <h2 className="mb-4 text-lg font-semibold text-gray-800">จำนวนตามหน่วยงาน</h2>
          <table className="w-full text-sm">
            <tbody>
              {d.byDepartment.map((row) => (
                <tr key={row.name} className="border-b border-gray-100 last:border-0">
                  <td className="py-2.5 text-gray-700">{row.name}</td>
                  <td className="text-right font-medium text-gray-800">{row.count}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      </div>
    </>
  )
}
