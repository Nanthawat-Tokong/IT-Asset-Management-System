import { assetStatusLabel } from '../lib/labels'
import type { AssetStatus } from '../types/api'

const tones: Record<AssetStatus, string> = {
  IN_USE: 'bg-green-100 text-green-800',
  SPARE: 'bg-sky-100 text-sky-800',
  REPAIR: 'bg-orange-100 text-orange-800',
  DISPOSED: 'bg-slate-200 text-slate-700',
}

export function StatusBadge({ status }: { status: AssetStatus }) {
  return (
    <span className={`inline-block whitespace-nowrap rounded-full px-2 py-0.5 text-xs font-semibold ${tones[status]}`}>
      {assetStatusLabel[status]}
    </span>
  )
}
