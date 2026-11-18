import { useEffect, useId, useRef, useState } from 'react'
import { Modal } from './Modal'
import { inputClass, primaryButton } from './styles'

type Tab = 'camera' | 'paste'

interface QrScanDialogProps {
  open: boolean
  onClose(): void
  onResult(text: string): void
}

function cameraIsAvailable(): boolean {
  return Boolean(globalThis.navigator?.mediaDevices?.getUserMedia)
}

export function QrScanDialog({ open, onClose, onResult }: QrScanDialogProps) {
  if (!open) return null
  return <ScanContent onClose={onClose} onResult={onResult} />
}

function ScanContent({ onClose, onResult }: Omit<QrScanDialogProps, 'open'>) {
  const [tab, setTab] = useState<Tab>(cameraIsAvailable() ? 'camera' : 'paste')
  const [text, setText] = useState('')

  return (
    <Modal title="สแกน QR" onClose={onClose}>
      <div role="tablist" aria-label="วิธีอ่าน QR" className="mb-4 flex gap-1 border-b border-slate-200">
        {(
          [
            ['camera', 'กล้อง'],
            ['paste', 'วางข้อความ'],
          ] as const
        ).map(([value, label]) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={tab === value}
            className={`-mb-px border-b-2 px-3 py-2 text-sm font-semibold ${tab === value ? 'border-blue-700 text-blue-800' : 'border-transparent text-slate-600'}`}
            onClick={() => setTab(value)}
          >
            {label}
          </button>
        ))}
      </div>

      {tab === 'camera' ? (
        <CameraReader onResult={onResult} />
      ) : (
        <div className="space-y-3">
          <label htmlFor="qr-text" className="block text-sm font-semibold text-slate-700">
            ข้อความจาก QR
          </label>
          <textarea id="qr-text" className={inputClass} rows={8} value={text} onChange={(event) => setText(event.target.value)} />
          <div className="flex justify-end">
            <button type="button" className={primaryButton} disabled={!text.trim()} onClick={() => onResult(text)}>
              ใช้ข้อความนี้
            </button>
          </div>
        </div>
      )}
    </Modal>
  )
}

function CameraReader({ onResult }: { onResult(text: string): void }) {
  const readerId = `qr-reader-${useId().replace(/[^a-zA-Z0-9]/g, '')}`
  const [error, setError] = useState<string | null>(null)
  const onResultRef = useRef(onResult)

  useEffect(() => {
    onResultRef.current = onResult
  }, [onResult])

  useEffect(() => {
    let closed = false
    let running = false
    let handled = false
    let stopScanner: () => Promise<void> = async () => {}

    async function start() {
      try {
        const { Html5Qrcode } = await import('html5-qrcode')
        if (closed) return

        const scanner = new Html5Qrcode(readerId, false)
        stopScanner = async () => {
          if (!running) return
          running = false
          await scanner.stop()
          scanner.clear()
        }

        await scanner.start(
          { facingMode: 'environment' },
          { fps: 10, qrbox: { width: 250, height: 250 } },
          (decodedText) => {
            if (handled) return
            handled = true
            void stopScanner()
              .catch(() => {})
              .finally(() => onResultRef.current(decodedText))
          },
          () => {}, // Called for every frame without a QR code.
        )
        running = true
        if (closed) await stopScanner()
      } catch {
        if (!closed) setError('เปิดกล้องไม่ได้ กรุณาอนุญาตการใช้กล้อง หรือใช้แท็บ "วางข้อความ" แทน')
      }
    }

    void start()
    return () => {
      closed = true
      void stopScanner().catch(() => {})
    }
  }, [readerId])

  return (
    <div>
      <div id={readerId} className="overflow-hidden rounded-md bg-slate-100" />
      {error && (
        <p role="alert" className="mt-2 text-sm text-red-700">
          {error}
        </p>
      )}
    </div>
  )
}
