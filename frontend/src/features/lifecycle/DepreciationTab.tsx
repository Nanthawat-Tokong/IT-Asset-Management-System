import { Spinner } from '../../components/Spinner'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { useDepreciation } from './api'

function baht(value: number | null): string {
  return value === null ? '-' : value.toLocaleString('th-TH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

export function DepreciationTab({ assetId }: { assetId: string }) {
  const query = useDepreciation(assetId)
  if (query.isLoading) return <Spinner />
  if (query.error || !query.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(query.error)}
      </p>
    )
  }

  const d = query.data
  if (d.schedule.length === 0) {
    return <p className="text-sm text-slate-600">ยังคำนวณค่าเสื่อมราคาไม่ได้ (ต้องมีวันที่ซื้อและราคามากกว่า 1 บาท)</p>
  }

  return (
    <div className="space-y-4">
      <dl className="grid gap-2 text-sm sm:grid-cols-3">
        <div><dt className="text-slate-500">ราคาซื้อ</dt><dd>{baht(d.purchasePrice)}</dd></div>
        <div><dt className="text-slate-500">ค่าเสื่อมสะสม ณ {formatThaiDate(d.asOf)}</dt><dd>{baht(d.accumulatedDepreciation)}</dd></div>
        <div><dt className="text-slate-500">มูลค่าตามบัญชี</dt><dd className="font-semibold">{baht(d.bookValue)}</dd></div>
      </dl>
      <table className="w-full text-sm">
        <thead>
          <tr className="border-b border-slate-200 text-left text-slate-500">
            <th className="py-1">ปีงบประมาณ</th><th>ช่วง</th><th className="text-right">ค่าเสื่อม</th><th className="text-right">สะสม</th><th className="text-right">คงเหลือ</th>
          </tr>
        </thead>
        <tbody>
          {d.schedule.map((r) => (
            <tr key={r.fiscalYear} className="border-b border-slate-100">
              <td className="py-1">{r.fiscalYearBe}</td>
              <td>{formatThaiDate(r.periodStart)} – {formatThaiDate(r.periodEnd)}</td>
              <td className="text-right">{baht(r.amount)}</td>
              <td className="text-right">{baht(r.accumulatedEnd)}</td>
              <td className="text-right">{baht(r.bookValueEnd)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
