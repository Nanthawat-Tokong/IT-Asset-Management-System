const DAY_MS = 24 * 60 * 60 * 1000
const BANGKOK_OFFSET_MS = 7 * 60 * 60 * 1000
const SOON_DAYS = 30

export type WarrantyTone = 'none' | 'expired' | 'soon' | 'ok'

export function todayInBangkok(now: Date = new Date()): string {
  return new Date(now.getTime() + BANGKOK_OFFSET_MS).toISOString().slice(0, 10)
}

export function addDays(date: string, days: number): string {
  return new Date(Date.parse(`${date}T00:00:00Z`) + days * DAY_MS).toISOString().slice(0, 10)
}

export function warrantyTone(warrantyEnd: string | null, today: string): WarrantyTone {
  if (!warrantyEnd) return 'none'
  if (warrantyEnd < today) return 'expired'
  return warrantyEnd <= addDays(today, SOON_DAYS) ? 'soon' : 'ok'
}

export const warrantyToneClass: Record<WarrantyTone, string> = {
  none: 'text-slate-500',
  expired: 'font-semibold text-red-700',
  soon: 'font-semibold text-orange-700',
  ok: 'text-slate-700',
}
