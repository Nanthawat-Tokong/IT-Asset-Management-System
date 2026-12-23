import { Link } from 'react-router'
import { secondaryButton } from '../../components/styles'
import type { QrParseResult } from '../../types/api'
import type { QrNotice } from './applyQrResult'

interface QrNoticesProps {
  notices: QrNotice[]
  parsed: QrParseResult
  vendorId: string
  busy: boolean
  onCreateVendor(): void
  onCreateContract(): void
}

function contractBlockedReason(parsed: QrParseResult, vendorId: string): string | null {
  if (!parsed.warrantyStart || !parsed.warrantyEnd) return 'QR ไม่มีวันเริ่มและวันสิ้นสุด'
  return vendorId ? null : 'กรุณาเลือกหรือสร้างผู้ขายก่อน'
}

export function QrNotices({ notices, parsed, vendorId, busy, onCreateVendor, onCreateContract }: QrNoticesProps) {
  if (notices.length === 0) return null
  const blocked = contractBlockedReason(parsed, vendorId)

  return (
    <ul aria-label="ผลการอ่าน QR" className="mb-4 space-y-2">
      {notices.map((notice) => (
        <li key={`${notice.kind}:${notice.text}`} className="rounded-md bg-amber-50 p-3 text-sm text-amber-950">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span>{notice.text}</span>
            {notice.kind === 'vendor-missing' && (
              <button type="button" className={secondaryButton} disabled={busy} onClick={onCreateVendor}>
                สร้างผู้ขายจาก QR
              </button>
            )}
            {notice.kind === 'contract-missing' && (
              <span className="flex items-center gap-2">
                {blocked && <span className="text-xs">{blocked}</span>}
                <button type="button" className={secondaryButton} disabled={busy || blocked !== null} onClick={onCreateContract}>
                  สร้างสัญญาจาก QR
                </button>
              </span>
            )}
            {notice.kind === 'existing-asset' && notice.assetId && (
              <Link to={`/assets/${notice.assetId}`} className={secondaryButton}>
                เปิดทรัพย์สินเดิม
              </Link>
            )}
          </div>
          {notice.rawText && (
            <pre className="mt-2 max-h-40 overflow-auto whitespace-pre-wrap break-all rounded bg-surface p-2 font-sans text-xs text-slate-800">
              {notice.rawText}
            </pre>
          )}
        </li>
      ))}
    </ul>
  )
}
