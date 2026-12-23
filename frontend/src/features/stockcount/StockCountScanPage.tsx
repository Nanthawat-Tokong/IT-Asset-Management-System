import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { PageHeader } from '../../components/PageHeader'
import { QrScanDialog } from '../../components/QrScanDialog'
import { Spinner } from '../../components/Spinner'
import { inputClass, linkButton, primaryButton, secondaryButton } from '../../components/styles'
import { ApiError } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import { scanOutcomeLabel } from '../../lib/labels'
import type { ScanResultDto } from '../../types/api'
import { useAssetList } from '../assets/api'
import { ALL_OPTIONS, locationHooks } from '../masterdata/hooks'
import { useOfflineScans, useScan, useStockCount } from './api'

// One context for the page: iOS allows only a few and stops sounding when a new one is made for every beep.
let audio: AudioContext | null = null

/** Short beep and vibration so staff can keep their eyes on the shelf. Both are best effort. */
function feedback(outcome: ScanResultDto['outcome'] | 'QUEUED') {
  try {
    navigator.vibrate?.(outcome === 'FOUND' ? 80 : [80, 60, 80])
    const Audio = globalThis.AudioContext
    if (!Audio) return
    audio ??= new Audio()
    const context = audio
    void context.resume?.()
    const oscillator = context.createOscillator()
    oscillator.frequency.value = outcome === 'FOUND' ? 880 : 330
    oscillator.connect(context.destination)
    oscillator.start()
    oscillator.stop(context.currentTime + 0.12)
  } catch {
    // Feedback is optional.
  }
}

function ManualSearch({ onPick }: { onPick(assetCode: string): void }) {
  const [q, setQ] = useState('')
  const term = q.trim()
  const assets = useAssetList({ q: term || undefined, pageSize: 5 })

  return (
    <div className="mt-3 space-y-2">
      <Field label="ค้นหาเอง (รหัส, Serial, ยี่ห้อ)">
        <input className={inputClass} value={q} maxLength={200} onChange={(e) => setQ(e.target.value)} />
      </Field>
      {term && (
        <ul className="divide-y divide-slate-200 rounded-md border border-slate-200 bg-surface">
          {assets.data?.items.map((a) => (
            <li key={a.id} className="flex items-center justify-between gap-2 p-2 text-sm">
              <span>{`${a.assetCode} — ${a.brand} ${a.model}`}</span>
              <button type="button" className={linkButton} onClick={() => onPick(a.assetCode)}>
                บันทึกว่าพบ
              </button>
            </li>
          ))}
          {assets.data?.items.length === 0 && <li className="p-2 text-sm text-slate-600">ไม่พบรายการ</li>}
        </ul>
      )}
    </div>
  )
}

export function StockCountScanPage() {
  const { id = '' } = useParams()
  const count = useStockCount(id)
  const locations = locationHooks.useList(ALL_OPTIONS)
  const scan = useScan(id)
  const [locationId, setLocationId] = useState('')
  const [scanning, setScanning] = useState(false)
  const [last, setLast] = useState<ScanResultDto | null>(null)
  const offline = useOfflineScans()

  if (count.isLoading) return <Spinner />
  if (count.error || !count.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(count.error)}
      </p>
    )
  }
  if (count.data.status !== 'OPEN') {
    return (
      <p role="alert" className="text-sm text-red-700">
        รอบตรวจนับนี้ปิดแล้ว <Link className={linkButton} to={`/stock-counts/${id}`}>ดูผล</Link>
      </p>
    )
  }

  const submit = (text: string) => {
    setScanning(false)
    const scannedAt = new Date().toISOString()
    // No signal: keep the scan on the phone and send it later, instead of losing it.
    const keep = () => {
      offline.keep({ countId: id, text, locationId, scannedAt })
      setLast(null)
      feedback('QUEUED')
      toast.info('ไม่มีสัญญาณ บันทึกไว้ในเครื่องแล้ว จะส่งให้เองเมื่อกลับมาออนไลน์')
    }
    if (!navigator.onLine) {
      keep()
      return
    }
    scan.mutate(
      { text, locationId },
      {
        onSuccess: (result) => {
          setLast(result)
          feedback(result.outcome)
        },
        onError: (error) => (error instanceof ApiError ? toast.error(errorMessage(error)) : keep()),
      },
    )
  }

  const good = last?.outcome === 'FOUND'
  return (
    <>
      <PageHeader
        title={`สแกน: ${count.data.name}`}
        actions={
          <Link className={secondaryButton} to={`/stock-counts/${id}`}>
            ดูผล
          </Link>
        }
      />
      <div className="max-w-xl space-y-3">
        <Field label="สถานที่ที่กำลังตรวจ" required>
          <select className={inputClass} value={locationId} onChange={(e) => setLocationId(e.target.value)}>
            <option value="">เลือกสถานที่</option>
            {locations.data?.items
              .filter((l) => l.isActive)
              .map((l) => (
                <option key={l.id} value={l.id}>
                  {l.name}
                </option>
              ))}
          </select>
        </Field>
        <button type="button" className={`${primaryButton} w-full py-3 text-base`} disabled={!locationId || scan.isPending} onClick={() => setScanning(true)}>
          สแกน QR
        </button>
        <p className="text-sm text-slate-600">
          ตรวจแล้ว {count.data.total - count.data.pending} / {count.data.total} รายการ
        </p>

        {offline.waiting > 0 && (
          <div role="status" className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-brand-300 bg-brand-50 p-3 text-sm">
            <span>{`รอส่ง ${offline.waiting} รายการ (บันทึกไว้ในเครื่อง จะส่งเองเมื่อมีสัญญาณ)`}</span>
            <button type="button" className={linkButton} onClick={() => void offline.flush()}>
              ส่งตอนนี้
            </button>
          </div>
        )}
        {offline.failures.length > 0 && (
          <div role="alert" className="rounded-md border border-red-300 bg-red-50 p-3 text-sm">
            <p className="font-semibold">{`ส่งไม่สำเร็จ ${offline.failures.length} รายการ`}</p>
            <ul className="list-disc pl-5">
              {offline.failures.map((message, index) => (
                <li key={index}>{message}</li>
              ))}
            </ul>
            <button type="button" className={linkButton} onClick={offline.clearFailures}>
              ปิด
            </button>
          </div>
        )}

        {last && (
          <div role="status" className={`rounded-md border p-3 ${good ? 'border-green-300 bg-green-50' : 'border-amber-300 bg-amber-50'}`}>
            <p className="font-semibold">{scanOutcomeLabel[last.outcome]}</p>
            {last.assetCode && <p className="text-sm">{`${last.assetCode} ${last.assetName ?? ''}`}</p>}
            {last.outcome === 'NOT_FOUND' && (
              <>
                <p className="mt-1 text-sm text-slate-700">ข้อความที่สแกน:</p>
                <pre className="whitespace-pre-wrap break-words rounded bg-surface p-2 text-xs">{last.rawText}</pre>
                <ManualSearch onPick={submit} />
              </>
            )}
          </div>
        )}
      </div>
      <QrScanDialog open={scanning} onClose={() => setScanning(false)} onResult={submit} />
    </>
  )
}
