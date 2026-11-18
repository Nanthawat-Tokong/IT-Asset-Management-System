const BANGKOK_OFFSET_MS = 7 * 60 * 60 * 1000

const thaiDateFormat = new Intl.DateTimeFormat('th-TH', {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
  timeZone: 'UTC',
})

/** `'2025-04-01'` → `'1 เม.ย. 2568'`. The date part is shown as written, with no time zone shift. */
export function formatThaiDate(iso: string | null | undefined): string {
  if (!iso) return '-'
  const date = new Date(`${iso.slice(0, 10)}T00:00:00Z`)
  return Number.isNaN(date.getTime()) ? '-' : thaiDateFormat.format(date)
}

/** UTC timestamp → Thai date and 24-hour time in Thai time (UTC+7, no daylight saving). */
export function formatThaiDateTime(iso: string | null | undefined): string {
  if (!iso) return '-'
  const instant = new Date(iso)
  if (Number.isNaN(instant.getTime())) return '-'
  const bangkok = new Date(instant.getTime() + BANGKOK_OFFSET_MS).toISOString()
  return `${formatThaiDate(bangkok)} ${bangkok.slice(11, 16)}`
}

export function toBuddhistYear(ceYear: number): number {
  return ceYear + 543
}
