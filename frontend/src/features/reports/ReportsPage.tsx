import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { PageHeader } from '../../components/PageHeader'
import { Spinner } from '../../components/Spinner'
import { inputClass, primaryButton } from '../../components/styles'
import { ApiError, apiFetch } from '../../lib/api'
import { toChristianYear } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { assetStatusLabel } from '../../lib/labels'
import type { AssetDetailDto, AssetStatus, ReportCatalogItem } from '../../types/api'
import { ALL_OPTIONS, categoryHooks, departmentHooks, locationHooks } from '../masterdata/hooks'

type ParamKind = 'category' | 'location' | 'department' | 'status' | 'date' | 'number' | 'fiscalYear' | 'assetCode' | 'assetCodes'

const PARAMS: Record<string, { name: string; label: string; kind: ParamKind; required?: boolean }[]> = {
  'asset-register': [
    { name: 'categoryId', label: 'ประเภท', kind: 'category' },
    { name: 'locationId', label: 'สถานที่', kind: 'location' },
    { name: 'departmentId', label: 'หน่วยงาน', kind: 'department' },
    { name: 'status', label: 'สถานะ', kind: 'status' },
  ],
  'asset-ledger': [{ name: 'assetId', label: 'รหัสทรัพย์สิน (เช่น IT-000123)', kind: 'assetCode', required: true }],
  'depreciation-summary': [
    { name: 'fiscalYear', label: 'ปีงบประมาณ (พ.ศ. เช่น 2569)', kind: 'fiscalYear', required: true },
    { name: 'categoryId', label: 'ประเภท', kind: 'category' },
  ],
  expiring: [{ name: 'days', label: 'ภายในกี่วัน', kind: 'number' }],
  'repair-history': [
    { name: 'fromDate', label: 'ตั้งแต่วันที่', kind: 'date' },
    { name: 'toDate', label: 'ถึงวันที่', kind: 'date' },
    { name: 'categoryId', label: 'ประเภท', kind: 'category' },
  ],
  disposals: [
    { name: 'fromDate', label: 'ตั้งแต่วันที่', kind: 'date' },
    { name: 'toDate', label: 'ถึงวันที่', kind: 'date' },
  ],
  'qr-labels': [{ name: 'assetIds', label: 'รหัสทรัพย์สิน (คั่นด้วยจุลภาคหรือขึ้นบรรทัดใหม่ สูงสุด 200)', kind: 'assetCodes', required: true }],
  'qr-label-roll': [{ name: 'assetIds', label: 'รหัสทรัพย์สิน (คั่นด้วยจุลภาคหรือขึ้นบรรทัดใหม่ สูงสุด 200)', kind: 'assetCodes', required: true }],
}

async function resolveAssetId(code: string): Promise<string> {
  const asset = await apiFetch<AssetDetailDto>(`/assets/by-code/${encodeURIComponent(code.trim())}`)
  return asset.id
}

export function ReportsPage() {
  const catalog = useQuery({
    queryKey: ['reports', 'catalog'],
    queryFn: ({ signal }) => apiFetch<ReportCatalogItem[]>('/reports', { signal }),
  })
  const categories = categoryHooks.useList(ALL_OPTIONS)
  const locations = locationHooks.useList(ALL_OPTIONS)
  const departments = departmentHooks.useList(ALL_OPTIONS)
  const [key, setKey] = useState('')
  const [values, setValues] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState(false)
  const [failure, setFailure] = useState<string | null>(null)

  if (catalog.isLoading) return <Spinner />
  if (catalog.error || !catalog.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(catalog.error)}
      </p>
    )
  }

  const selected = catalog.data.find((r) => r.key === key)
  const fields = PARAMS[key] ?? []
  const set = (name: string, value: string) => setValues((v) => ({ ...v, [name]: value }))

  const download = async (format: 'pdf' | 'xlsx') => {
    if (!selected) return
    setBusy(true)
    setFailure(null)
    try {
      const query = new URLSearchParams({ format })
      for (const f of fields) {
        const raw = (values[f.name] ?? '').trim()
        if (!raw) continue
        if (f.kind === 'assetCode') query.set(f.name, await resolveAssetId(raw))
        else if (f.kind === 'assetCodes') {
          const codes = raw.split(/[\s,]+/).filter(Boolean)
          query.set(f.name, (await Promise.all(codes.map(resolveAssetId))).join(','))
        } else if (f.kind === 'fiscalYear' && /^\d+$/.test(raw)) {
          // The API takes the Christian year; people here type the Buddhist one.
          query.set(f.name, String(toChristianYear(Number(raw))))
        } else query.set(f.name, raw)
      }
      const blob = await apiFetch<Blob>(`/reports/${key}?${query.toString()}`, { blob: true })
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `${key}.${format}`
      link.click()
      URL.revokeObjectURL(url)
      toast.success('ดาวน์โหลดรายงานแล้ว')
    } catch (error) {
      // A 503 means the report service is down; the rest of the system keeps working.
      setFailure(error instanceof ApiError && error.status === 404 ? 'ไม่พบทรัพย์สินตามรหัสที่ระบุ' : errorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  const select = (name: string, items: { id: string; name: string }[] | undefined) => (
    <select className={inputClass} value={values[name] ?? ''} onChange={(e) => set(name, e.target.value)}>
      <option value="">ทั้งหมด</option>
      {items?.map((i) => (
        <option key={i.id} value={i.id}>
          {i.name}
        </option>
      ))}
    </select>
  )

  return (
    <>
      <PageHeader title="รายงาน" />
      <div className="max-w-xl space-y-3">
        <Field label="เลือกรายงาน">
          <select
            className={inputClass}
            value={key}
            onChange={(e) => {
              setKey(e.target.value)
              setValues({})
              setFailure(null)
            }}
          >
            <option value="">-- เลือก --</option>
            {catalog.data.map((r) => (
              <option key={r.key} value={r.key}>
                {r.title}
              </option>
            ))}
          </select>
        </Field>

        {fields.map((f) => (
          <Field key={f.name} label={f.label} required={f.required}>
            {f.kind === 'category' ? select(f.name, categories.data?.items)
              : f.kind === 'location' ? select(f.name, locations.data?.items)
              : f.kind === 'department' ? select(f.name, departments.data?.items)
              : f.kind === 'status' ? (
                <select className={inputClass} value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)}>
                  <option value="">ทั้งหมด</option>
                  {(Object.keys(assetStatusLabel) as AssetStatus[]).map((s) => (
                    <option key={s} value={s}>
                      {assetStatusLabel[s]}
                    </option>
                  ))}
                </select>
              ) : f.kind === 'assetCodes' ? (
                <textarea className={inputClass} rows={3} value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)} />
              ) : (
                <input
                  className={inputClass}
                  type={f.kind === 'date' ? 'date' : f.kind === 'number' || f.kind === 'fiscalYear' ? 'number' : 'text'}
                  value={values[f.name] ?? ''}
                  onChange={(e) => set(f.name, e.target.value)}
                />
              )}
          </Field>
        ))}

        {failure && (
          <p role="alert" className="rounded-md bg-red-50 p-2 text-sm text-red-800">
            {failure}
          </p>
        )}

        {selected && (
          <div className="flex gap-2">
            <button type="button" className={primaryButton} disabled={busy} onClick={() => void download('pdf')}>
              ดาวน์โหลด PDF
            </button>
            {!selected.pdfOnly && (
              <button type="button" className={primaryButton} disabled={busy} onClick={() => void download('xlsx')}>
                ดาวน์โหลด Excel
              </button>
            )}
          </div>
        )}
      </div>
    </>
  )
}
