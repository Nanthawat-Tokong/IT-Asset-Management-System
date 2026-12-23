import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { ConfirmDialog } from './ConfirmDialog'
import { Modal } from './Modal'

function Opener({ autoFocus }: { autoFocus?: boolean }) {
  const [open, setOpen] = useState(false)
  return (
    <>
      <button type="button" onClick={() => setOpen(true)}>
        เปิด
      </button>
      <button type="button">ปุ่มหลังหน้าต่าง</button>
      {open && (
        <Modal title="หน้าต่างทดสอบ" onClose={() => setOpen(false)}>
          <input aria-label="ชื่อ" autoFocus={autoFocus} />
          <button type="button">บันทึก</button>
        </Modal>
      )}
    </>
  )
}

describe('Modal focus', () => {
  it('moves focus into the dialog when it opens', async () => {
    render(<Opener />)
    await userEvent.click(screen.getByRole('button', { name: 'เปิด' }))

    expect(screen.getByRole('dialog').contains(document.activeElement)).toBe(true)
  })

  it('keeps a field that asked for focus focused', async () => {
    render(<Opener autoFocus />)
    await userEvent.click(screen.getByRole('button', { name: 'เปิด' }))

    expect(screen.getByRole('textbox', { name: 'ชื่อ' })).toHaveFocus()
  })

  it('keeps Tab inside the dialog in both directions', async () => {
    render(<Opener />)
    await userEvent.click(screen.getByRole('button', { name: 'เปิด' }))
    const close = screen.getByRole('button', { name: 'ปิด' })
    const save = screen.getByRole('button', { name: 'บันทึก' })

    save.focus()
    await userEvent.tab()
    expect(close).toHaveFocus()

    await userEvent.tab({ shift: true })
    expect(save).toHaveFocus()
  })

  it('gives focus back to the button that opened it', async () => {
    render(<Opener />)
    const opener = screen.getByRole('button', { name: 'เปิด' })
    await userEvent.click(opener)
    await userEvent.keyboard('{Escape}')

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(opener).toHaveFocus()
  })
})

describe('ConfirmDialog while busy', () => {
  it('cannot be cancelled or closed until the action finishes', async () => {
    const onCancel = vi.fn()
    render(<ConfirmDialog title="ลบ" message="ยืนยัน?" confirmLabel="ลบ" busy onConfirm={vi.fn()} onCancel={onCancel} />)

    expect(screen.getByRole('button', { name: 'ยกเลิก' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'ปิด' })).toBeDisabled()
    await userEvent.keyboard('{Escape}')

    expect(onCancel).not.toHaveBeenCalled()
  })

  describe('a dialog opened from inside another', () => {
    function Nested() {
      const [outer, setOuter] = useState(true)
      const [inner, setInner] = useState(false)
      return outer ? (
        <Modal title="แก้ไขสัญญา" onClose={() => setOuter(false)}>
          <button type="button">บันทึก</button>
          <button type="button" onClick={() => setInner(true)}>
            ลบไฟล์
          </button>
          {inner && (
            <Modal title="ยืนยันการลบ" onClose={() => setInner(false)}>
              <button type="button">ตกลง</button>
              <button type="button">ยกเลิก</button>
            </Modal>
          )}
        </Modal>
      ) : null
    }

    it('Escape closes only the top one', async () => {
      const user = userEvent.setup()
      render(<Nested />)
      await user.click(screen.getByRole('button', { name: 'ลบไฟล์' }))

      await user.keyboard('{Escape}')
      expect(screen.queryByRole('dialog', { name: 'ยืนยันการลบ' })).not.toBeInTheDocument()
      expect(screen.getByRole('dialog', { name: 'แก้ไขสัญญา' })).toBeInTheDocument()

      await user.keyboard('{Escape}')
      expect(screen.queryByRole('dialog', { name: 'แก้ไขสัญญา' })).not.toBeInTheDocument()
    })

    it('Tab goes round the top one only', async () => {
      const user = userEvent.setup()
      render(<Nested />)
      await user.click(screen.getByRole('button', { name: 'ลบไฟล์' }))
      const inner = screen.getByRole('dialog', { name: 'ยืนยันการลบ' })
      within(inner).getByRole('button', { name: 'ยกเลิก' }).focus()

      await user.tab()
      expect(within(inner).getByRole('button', { name: 'ปิด' })).toHaveFocus()
      await user.tab({ shift: true })
      expect(within(inner).getByRole('button', { name: 'ยกเลิก' })).toHaveFocus()
    })
  })
})
