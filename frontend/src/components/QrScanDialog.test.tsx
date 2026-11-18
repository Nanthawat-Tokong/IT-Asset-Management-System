import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterAll, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { QrScanDialog } from './QrScanDialog'

const scanner = vi.hoisted(() => ({ start: vi.fn(), stop: vi.fn(), clear: vi.fn() }))

vi.mock('html5-qrcode', () => ({
  // Created with `new`, so this has to be a normal function.
  Html5Qrcode: function Html5Qrcode() {
    return scanner
  },
}))

async function openScanner(onResult = vi.fn(), onClose = vi.fn()) {
  const view = render(<QrScanDialog open onClose={onClose} onResult={onResult} />)
  await waitFor(() => expect(scanner.start).toHaveBeenCalledOnce())
  await act(async () => {}) // Lets the scanner finish starting.
  const [camera, config, onScan] = scanner.start.mock.calls[0]
  return { ...view, camera, config, onScan, onResult, onClose }
}

describe('QrScanDialog', () => {
  beforeAll(() => {
    Object.defineProperty(navigator, 'mediaDevices', { configurable: true, value: { getUserMedia: vi.fn() } })
  })

  afterAll(() => {
    Reflect.deleteProperty(navigator, 'mediaDevices')
  })

  beforeEach(() => {
    scanner.start.mockReset().mockResolvedValue(null)
    scanner.stop.mockReset().mockResolvedValue(undefined)
    scanner.clear.mockReset()
  })

  it('works on a large picture, because vendor stickers hold long Thai text', async () => {
    const { camera, config } = await openScanner()

    expect(camera).toEqual({ facingMode: 'environment' })
    expect(config).toMatchObject({
      disableFlip: true,
      videoConstraints: { facingMode: 'environment', width: { ideal: 1920 }, height: { ideal: 1080 } },
    })
    expect(config.qrbox(960, 720)).toEqual({ width: 648, height: 648 })
    expect(config.qrbox(960, 1280)).toEqual({ width: 864, height: 864 })
    expect(document.querySelector('[id^="qr-reader-"]')).toHaveStyle({ width: '960px' })
  })

  it('stops the camera and reports only the first read', async () => {
    const { onScan, onResult } = await openScanner()

    onScan('ข้อความแรก')
    onScan('ข้อความซ้ำ')

    await waitFor(() => expect(onResult).toHaveBeenCalledWith('ข้อความแรก'))
    expect(onResult).toHaveBeenCalledOnce()
    expect(scanner.stop).toHaveBeenCalledOnce()
  })

  it('stops the camera when the dialog closes', async () => {
    const { rerender, onResult, onClose } = await openScanner()

    rerender(<QrScanDialog open={false} onClose={onClose} onResult={onResult} />)

    await waitFor(() => expect(scanner.stop).toHaveBeenCalledOnce())
  })

  it('explains a refused camera and still offers the paste tab', async () => {
    scanner.start.mockRejectedValue(new Error('denied'))
    await openScanner()

    expect(await screen.findByRole('alert')).toHaveTextContent('เปิดกล้องไม่ได้')
    await userEvent.setup().click(screen.getByRole('tab', { name: 'วางข้อความ' }))
    expect(screen.getByLabelText('ข้อความจาก QR')).toBeInTheDocument()
  })
})
