import { primaryButton, secondaryButton } from './styles'

export function FormActions({ busy, onCancel }: { busy?: boolean; onCancel: () => void }) {
  return (
    <div className="flex justify-end gap-2 pt-2">
      <button type="button" className={secondaryButton} onClick={onCancel}>
        ยกเลิก
      </button>
      <button type="submit" className={primaryButton} disabled={busy}>
        บันทึก
      </button>
    </div>
  )
}
