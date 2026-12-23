/**
 * Scans made without a connection wait here (in the browser's storage, so they survive the screen locking or the
 * tab being closed) and are sent in order once the phone is back online. The server treats a repeated scan as
 * "already scanned", so sending one twice never changes a result.
 */
export interface QueuedScan {
  id: string
  countId: string
  text: string
  locationId: string
  /** When it was scanned, so the result keeps the real time. */
  scannedAt: string
  /** Who scanned it: only that user's session sends it, so the audit trail names the right person. */
  userId?: string
}

const KEY = 'itasset.offlineScans.v1'

// Same labels as the server's LicenseKeyText. No lookbehind: older iOS Safari cannot parse it.
const LABEL =
  'licen[cs]e(?:[ \\t]*(?:key|no\\.?|number|code))?|product[ \\t]*key|activation[ \\t]*(?:key|code)|serial[ \\t]*key|cd[ \\t]*key' +
  '|ไลเซนส์|ไลเซ้นส์|ลิขสิทธิ์|คีย์ผลิตภัณฑ์|คีย์|รหัสไลเซนส์|รหัสไลเซ้นส์|รหัสลิขสิทธิ์'
const LABELLED = new RegExp(`^([ \\t]*(?:${LABEL})[ \\t]*[:：=][ \\t]*)[^\\r\\n]*\\S`, 'gimu')
const KEY_LABEL_SPACE = new RegExp('^([ \\t]*(?:product|activation|serial|cd|licen[cs]e)[ \\t]*key[ \\t]+)[^\\r\\n]*\\S', 'gimu')
// The common 5x5 product key shape, even without a label.
const PRODUCT_KEY = /\b[A-Z0-9]{5}(?:-[A-Z0-9]{5}){4}\b/gi

/** A licence key never rests on the phone: it is masked before the scan is stored. */
export function maskLicenseKeys(text: string): string {
  return text.replace(LABELLED, '$1***').replace(KEY_LABEL_SPACE, '$1***').replace(PRODUCT_KEY, '***')
}

/** Scans that this user may send. Entries saved before userId existed belong to whoever is signed in. */
export function scansOf(queue: QueuedScan[], userId: string | undefined): QueuedScan[] {
  return queue.filter((scan) => !scan.userId || scan.userId === userId)
}

export function readQueue(): QueuedScan[] {
  try {
    const value = JSON.parse(localStorage.getItem(KEY) ?? '[]') as unknown
    return Array.isArray(value) ? (value as QueuedScan[]) : []
  } catch {
    return []
  }
}

function writeQueue(queue: QueuedScan[]): void {
  try {
    if (queue.length) localStorage.setItem(KEY, JSON.stringify(queue))
    else localStorage.removeItem(KEY)
  } catch {
    // Storage may be full or blocked; the scan then stays only in memory for this page.
  }
}

export function enqueueScan(scan: Omit<QueuedScan, 'id' | 'text'> & { text: string }): QueuedScan[] {
  const entry: QueuedScan = { ...scan, text: maskLicenseKeys(scan.text), id: crypto.randomUUID() }
  const queue = [...readQueue(), entry]
  writeQueue(queue)
  return queue
}

export function removeQueuedScan(id: string): QueuedScan[] {
  const queue = readQueue().filter((scan) => scan.id !== id)
  writeQueue(queue)
  return queue
}
