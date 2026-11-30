const BANGKOK_OFFSET_MS = 7 * 60 * 60 * 1000
const DAY_MS = 24 * 60 * 60 * 1000
const MIN_YEAR = 1950
const MAX_YEAR = 2200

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

/** A year typed in either era → Christian year. Buddhist years start at 2400 (1857 CE), far above any Christian year in use. */
export function toChristianYear(year: number): number {
  return year >= 2400 ? year - 543 : year
}

/** False for `yyyy-MM-dd` values outside the API's range, such as a Buddhist year typed by mistake. */
export function hasChristianYear(date: string): boolean {
  const year = Number(/^(\d{4})-/.exec(date)?.[1])
  return year >= MIN_YEAR && year <= MAX_YEAR
}

/** The instant a Thai calendar day begins, for API filters that take timestamps. */
export function startOfBangkokDay(date: string): string {
  return new Date(Date.parse(`${date}T00:00:00Z`) - BANGKOK_OFFSET_MS).toISOString()
}

export function startOfNextBangkokDay(date: string): string {
  return new Date(Date.parse(startOfBangkokDay(date)) + DAY_MS).toISOString()
}
