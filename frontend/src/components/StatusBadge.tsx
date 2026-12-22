import { assetStatusLabel } from '../lib/labels'
import type { AssetStatus } from '../types/api'

const tones: Record<AssetStatus, string> = {
  IN_USE: 'bg-green-50 text-green-700',
  SPARE: 'bg-brand-50 text-brand-600',
  REPAIR: 'bg-amber-50 text-amber-700',
  DISPOSED: 'bg-gray-100 text-gray-700',
}

export function StatusBadge({ status }: { status: AssetStatus }) {
  return (
    <span className={`inline-block whitespace-nowrap rounded-full px-2.5 py-0.5 text-xs font-medium ${tones[status]}`}>
      {assetStatusLabel[status]}
    </span>
  )
}
