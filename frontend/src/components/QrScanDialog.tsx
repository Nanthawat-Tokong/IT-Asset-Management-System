import { useEffect, useId, useLayoutEffect, useRef, useState } from 'react'
import { Modal } from './Modal'
import { inputClass, primaryButton } from './styles'

type Tab = 'camera' | 'paste'

// The decoder reads a picture the size of the scan box on this view. Vendor stickers hold
// long Thai text, so the view stays large and is only shrunk on screen.
const SCAN_VIEW_WIDTH = 960
const SCAN_BOX_RATIO = 0.9

const REAR_CAMERA = { facingMode: 'environment' }

const SCAN_CONFIG = {
  fps: 10,
  // Stickers are never mirrored, so a second attempt on each picture would only slow scanning.
  disableFlip: true,
  qrbox(viewWidth: number, viewHeight: number) {
    const side = Math.floor(Math.min(viewWidth, viewHeight) * SCAN_BOX_RATIO)
    return { width: side, height: side }
  },
  videoConstraints: { ...REAR_CAMERA, width: { ideal: 1920 }, height: { ideal: 1080 } },
}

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
            className={`-mb-px shrink-0 border-b-2 px-3 py-2 text-sm font-medium whitespace-nowrap ${tab === value ? 'border-brand-500 text-brand-500' : 'border-transparent text-gray-500 hover:text-gray-700'}`}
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

/** Shrinks the large scanner view to the width of its frame, and keeps the frame as tall as the result. */
function useFitToFrame() {
  const frameRef = useRef<HTMLDivElement>(null)
  const viewRef = useRef<HTMLDivElement>(null)

  useLayoutEffect(() => {
    const frame = frameRef.current
    const view = viewRef.current
    if (!frame || !view) return

    const fit = () => {
      const scale = frame.clientWidth / SCAN_VIEW_WIDTH
      view.style.transform = `scale(${scale})`
      frame.style.height = `${Math.round(view.offsetHeight * scale)}px`
    }
    fit()

    // Waiting for the next frame stops this resize from triggering the observer while it reports.
    let pending = 0
    const observer = new ResizeObserver(() => {
      cancelAnimationFrame(pending)
      pending = requestAnimationFrame(fit)
    })
    observer.observe(frame)
    observer.observe(view)

    return () => {
      cancelAnimationFrame(pending)
      observer.disconnect()
    }
  }, [])

  return { frameRef, viewRef }
}

function CameraReader({ onResult }: { onResult(text: string): void }) {
  const readerId = `qr-reader-${useId().replace(/[^a-zA-Z0-9]/g, '')}`
  const [error, setError] = useState<string | null>(null)
  const onResultRef = useRef(onResult)
  const { frameRef, viewRef } = useFitToFrame()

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
          REAR_CAMERA,
          SCAN_CONFIG,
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
      <div ref={frameRef} className="overflow-hidden rounded-md bg-slate-100">
        <div id={readerId} ref={viewRef} style={{ width: SCAN_VIEW_WIDTH, transformOrigin: 'top left' }} />
      </div>
      {error && (
        <p role="alert" className="mt-2 text-sm text-red-700">
          {error}
        </p>
      )}
    </div>
  )
}
